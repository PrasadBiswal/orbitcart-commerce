# Orbitcart database design

Twelve SQL Server databases, **one per service**. A service owns its database and never reads another
service's tables; it calls that service's API instead. The schema is defined as code (EF Core) and every
change ships as a reviewed migration in `src/services/<name>-api/Data/Migrations/`.

## Conventions

| Topic | Rule |
|---|---|
| Database name | `<Service>Db`, e.g. `CatalogDb`, `OrderDb` |
| Schema | `dbo` (the database is already the isolation boundary) |
| Tables | PascalCase, plural (`Orders`, `OrderLines`) |
| Primary keys | `Id uniqueidentifier`, generated client-side (EF sequential GUIDs; orders use GUID v7) |
| Cross-service ids | `CustomerId`, `ProductId`, `OrderId`... are plain GUID columns, **no foreign keys across databases** |
| Money | `decimal(18,2)` plus a `char(3)` ISO currency (`AUD`) |
| Strings | `nvarchar(n)` with an explicit length; codes and hashes are `varchar` / fixed-length `char` |
| Time | `datetime2`, always UTC, columns end in `Utc`; reporting adds a `date` column for grouping |
| Enums | Stored as readable strings (`varchar(20)`), e.g. `Status = 'Paid'` |
| Integrity | Check constraints for business rules (stock never negative, rating 1–5, total = subtotal + shipping) |
| Concurrency | `rowversion` on hot rows (`StockItems`, `Orders`): two writers cannot silently overwrite each other |
| Idempotency | Unique index on the business key a retry would repeat (`Payments.OrderId`, `Reservations.OrderId`, `Shipments.OrderId`) |
| Deletes | Products are soft-deleted (`IsActive = 0`) because orders, carts and reviews keep referring to them |
| Snapshots | Orders, carts and shipments copy name, price and address at the time of the action, so history never changes |

### How schema changes work

```text
change the entity / DbContext → dotnet ef migrations add <Name> --project src/services/<svc>/<svc>.csproj --output-dir Data/Migrations
→ review the generated migration in the PR → it is applied on startup (local) or by the migration Job (cluster)
```

Migrations are **forward-only**. Breaking changes use *expand → migrate → contract* (add the new column,
deploy code that writes both, backfill, then drop the old column in a later release), so the running
version never breaks during a rolling or canary deployment.

## Service map

```mermaid
flowchart LR
    identity[identity-api<br/>IdentityDb]
    customer[customer-api<br/>CustomerDb]
    catalog[catalog-api<br/>CatalogDb]
    pricing[pricing-api<br/>PricingDb]
    inventory[inventory-api<br/>InventoryDb]
    cart[cart-api<br/>CartDb]
    order[order-api<br/>OrderDb]
    payment[payment-api<br/>PaymentDb]
    shipping[shipping-api<br/>ShippingDb]
    notification[notification-api<br/>NotificationDb]
    review[review-api<br/>ReviewDb]
    reporting[reporting-api<br/>ReportingDb]

    identity -. JWT for every service .-> customer
    cart -->|product| catalog
    cart -->|price| pricing
    order -->|read / clear cart| cart
    order -->|reserve, commit, release| inventory
    order -->|charge, refund| payment
    order -->|create shipment| shipping
    order -->|email| notification
    order -->|order paid / cancelled| reporting
```

## ERDs per service

### identity-api — IdentityDb

```mermaid
erDiagram
    Users ||--o{ RefreshTokens : has
    Users {
        uniqueidentifier Id PK
        nvarchar256 Email
        nvarchar256 NormalizedEmail UK
        nvarchar100 DisplayName
        nvarchar512 PasswordHash "PBKDF2 (ASP.NET Core Identity hasher)"
        nvarchar20 Role "customer | admin"
        int FailedLoginCount
        datetime2 LockoutEndUtc "locked 15 min after 5 failures"
        datetime2 CreatedAtUtc
        datetime2 LastLoginAtUtc
    }
    RefreshTokens {
        uniqueidentifier Id PK
        uniqueidentifier UserId FK
        char64 TokenHash UK "SHA-256, raw token never stored"
        datetime2 ExpiresAtUtc
        datetime2 RevokedAtUtc
        char64 ReplacedByTokenHash "rotation chain"
    }
```

### customer-api — CustomerDb

```mermaid
erDiagram
    Customers ||--o{ Addresses : has
    Customers {
        uniqueidentifier Id PK "= identity user id (JWT sub)"
        nvarchar256 Email
        nvarchar100 FirstName
        nvarchar100 LastName
        nvarchar30 Phone
        datetime2 CreatedAtUtc
        datetime2 UpdatedAtUtc
    }
    Addresses {
        uniqueidentifier Id PK
        uniqueidentifier CustomerId FK
        nvarchar50 Label
        nvarchar200 RecipientName
        nvarchar200 Line1
        nvarchar200 Line2
        nvarchar100 City
        nvarchar100 State
        nvarchar20 PostalCode
        nchar2 Country
        bit IsDefault "exactly one per customer"
    }
```

### catalog-api — CatalogDb

```mermaid
erDiagram
    Categories ||--o{ Products : contains
    Categories {
        uniqueidentifier Id PK
        nvarchar100 Name UK
        varchar120 Slug UK
        nvarchar500 Description
    }
    Products {
        uniqueidentifier Id PK
        varchar64 Sku UK
        nvarchar200 Name
        nvarchar4000 Description
        uniqueidentifier CategoryId FK
        nvarchar100 Brand
        nvarchar500 ImageUrl
        bit IsActive "soft delete"
        datetime2 CreatedAtUtc
        datetime2 UpdatedAtUtc
    }
```

### pricing-api — PricingDb

```mermaid
erDiagram
    Prices {
        uniqueidentifier Id PK
        uniqueidentifier ProductId UK
        decimal Amount "CHECK > 0"
        char3 Currency
        datetime2 UpdatedAtUtc
    }
    Discounts {
        uniqueidentifier Id PK
        nvarchar100 Name
        uniqueidentifier ProductId "NULL = site-wide"
        decimal Percentage "CHECK 0-90"
        datetime2 StartsAtUtc
        datetime2 EndsAtUtc "CHECK > StartsAtUtc"
        bit IsActive
    }
```

Effective price = base price minus the **single best** active discount (discounts do not stack).

### inventory-api — InventoryDb

```mermaid
erDiagram
    StockItems {
        uniqueidentifier ProductId PK
        int OnHand "CHECK >= 0"
        int Reserved "CHECK 0..OnHand"
        rowversion RowVersion "optimistic concurrency"
        datetime2 UpdatedAtUtc
    }
    Reservations ||--|{ ReservationLines : contains
    Reservations {
        uniqueidentifier Id PK
        uniqueidentifier OrderId UK "idempotent per order"
        varchar20 Status "Active | Committed | Released"
        datetime2 CreatedAtUtc
        datetime2 ExpiresAtUtc "auto-released after 15 min"
        datetime2 CompletedAtUtc
    }
    ReservationLines {
        uniqueidentifier Id PK
        uniqueidentifier ReservationId FK
        uniqueidentifier ProductId
        int Quantity "CHECK > 0"
    }
```

`Available = OnHand - Reserved`. Reserve → `Reserved += q`; commit → `OnHand -= q, Reserved -= q`; release → `Reserved -= q`.

### cart-api — CartDb

```mermaid
erDiagram
    Carts ||--o{ CartItems : holds
    Carts {
        uniqueidentifier Id PK
        uniqueidentifier CustomerId UK "one cart per customer"
        datetime2 CreatedAtUtc
        datetime2 UpdatedAtUtc
    }
    CartItems {
        uniqueidentifier Id PK
        uniqueidentifier CartId FK
        uniqueidentifier ProductId "UK with CartId"
        nvarchar200 ProductName "snapshot"
        decimal UnitPrice "snapshot of final price"
        char3 Currency
        int Quantity "CHECK 1-99"
    }
```

### order-api — OrderDb

```mermaid
erDiagram
    Orders ||--|{ OrderLines : contains
    Orders ||--|{ OrderStatusHistory : records
    Orders {
        uniqueidentifier Id PK "GUID v7"
        varchar20 OrderNumber UK "OC-20261206-K7Q2MX"
        uniqueidentifier CustomerId
        nvarchar256 CustomerEmail
        varchar20 Status "Pending | Paid | PaymentFailed | Shipped | Delivered | Cancelled"
        decimal Subtotal
        decimal ShippingFee "9.95, free from 100"
        decimal Total "CHECK = Subtotal + ShippingFee"
        char3 Currency
        nvarchar200 ShipToName "address snapshot (ShipTo* columns)"
        uniqueidentifier ReservationId
        uniqueidentifier PaymentId
        uniqueidentifier ShipmentId
        nvarchar200 FailureReason
        rowversion RowVersion
        datetime2 CreatedAtUtc
        datetime2 UpdatedAtUtc
    }
    OrderLines {
        uniqueidentifier Id PK
        uniqueidentifier OrderId FK
        uniqueidentifier ProductId
        nvarchar200 ProductName
        decimal UnitPrice
        int Quantity "CHECK > 0"
        decimal LineTotal
    }
    OrderStatusHistory {
        uniqueidentifier Id PK
        uniqueidentifier OrderId FK
        varchar20 FromStatus
        varchar20 ToStatus
        nvarchar200 Reason
        datetime2 ChangedAtUtc
    }
```

```mermaid
stateDiagram-v2
    [*] --> Pending : checkout (stock reserved)
    Pending --> Paid : payment captured
    Pending --> PaymentFailed : declined (stock released)
    Pending --> Cancelled
    Paid --> Shipped : admin
    Paid --> Cancelled : refund issued
    Shipped --> Delivered : admin
    PaymentFailed --> [*]
    Delivered --> [*]
    Cancelled --> [*]
```

### payment-api — PaymentDb

```mermaid
erDiagram
    Payments ||--o{ Refunds : has
    Payments {
        uniqueidentifier Id PK
        uniqueidentifier OrderId UK "charge once per order"
        uniqueidentifier CustomerId
        decimal Amount "CHECK > 0"
        char3 Currency
        varchar20 Status "Succeeded | Declined | PartiallyRefunded | Refunded"
        varchar100 ProviderReference
        nvarchar200 FailureReason
        decimal RefundedAmount "CHECK 0..Amount"
        datetime2 CreatedAtUtc
        datetime2 UpdatedAtUtc
    }
    Refunds {
        uniqueidentifier Id PK
        uniqueidentifier PaymentId FK
        decimal Amount "CHECK > 0"
        nvarchar200 Reason
        datetime2 CreatedAtUtc
    }
```

No card data is stored: clients send a provider token (`tok_...`), Orbitcart keeps only the provider reference.

### shipping-api — ShippingDb

```mermaid
erDiagram
    Shipments ||--|{ TrackingEvents : logs
    Shipments {
        uniqueidentifier Id PK
        uniqueidentifier OrderId UK
        uniqueidentifier CustomerId
        nvarchar50 Carrier
        varchar30 TrackingNumber UK "ORB + yyMMdd + 6 digits"
        varchar20 Status "Created > InTransit > OutForDelivery > Delivered"
        nvarchar200 ShipToName "address snapshot (ShipTo* columns)"
        datetime2 CreatedAtUtc
        datetime2 DeliveredAtUtc
    }
    TrackingEvents {
        uniqueidentifier Id PK
        uniqueidentifier ShipmentId FK
        varchar20 Status
        nvarchar100 Location
        nvarchar500 Note
        datetime2 OccurredAtUtc
    }
```

### notification-api — NotificationDb

```mermaid
erDiagram
    Notifications {
        uniqueidentifier Id PK
        varchar10 Channel "Email | Sms"
        nvarchar256 Recipient
        nvarchar200 Subject
        nvarchar4000 Body
        uniqueidentifier CorrelationId "e.g. order id"
        varchar10 Status "Queued | Sent | Failed"
        int Attempts "max 3"
        nvarchar500 LastError
        datetime2 CreatedAtUtc
        datetime2 SentAtUtc
    }
```

The table is an **outbox**: the API stores the message (202 Accepted) and a background dispatcher sends it, retrying failures.

### review-api — ReviewDb

```mermaid
erDiagram
    Reviews {
        uniqueidentifier Id PK
        uniqueidentifier ProductId "UK with CustomerId"
        uniqueidentifier CustomerId
        nvarchar100 AuthorName
        tinyint Rating "CHECK 1-5"
        nvarchar120 Title
        nvarchar2000 Comment
        varchar10 Status "Published | Hidden"
        datetime2 CreatedAtUtc
        datetime2 UpdatedAtUtc
    }
```

### reporting-api — ReportingDb

```mermaid
erDiagram
    SalesOrders ||--|{ SalesOrderLines : contains
    SalesOrders {
        uniqueidentifier OrderId PK "from order events, idempotent"
        varchar30 OrderNumber
        uniqueidentifier CustomerId
        datetime2 OrderedAtUtc
        date OrderDate "grouping key, indexed"
        decimal Total
        char3 Currency
        int ItemCount
        bit IsCancelled
        datetime2 RecordedAtUtc
    }
    SalesOrderLines {
        uniqueidentifier Id PK
        uniqueidentifier OrderId FK
        uniqueidentifier ProductId
        nvarchar200 ProductName
        int Quantity
        decimal LineTotal
    }
```

A **read model**: filled by events from order-api, optimised for reports, never written by users.

## Seed data

`scripts/` holds idempotent seed scripts with fixed GUIDs so catalog, pricing and inventory line up:

| Script | Database | Content |
|---|---|---|
| `seed-catalog.sql` | CatalogDb | 3 categories, 8 products |
| `seed-pricing.sql` | PricingDb | Prices for the 8 products + one active discount |
| `seed-inventory.sql` | InventoryDb | Stock for the 8 products |

Run them after the services have created their databases (each script checks before inserting, so re-running is safe):

```powershell
sqlcmd -S localhost,1433 -U sa -P "<password>" -C -d CatalogDb   -i database/scripts/seed-catalog.sql
sqlcmd -S localhost,1433 -U sa -P "<password>" -C -d PricingDb   -i database/scripts/seed-pricing.sql
sqlcmd -S localhost,1433 -U sa -P "<password>" -C -d InventoryDb -i database/scripts/seed-inventory.sql
```
