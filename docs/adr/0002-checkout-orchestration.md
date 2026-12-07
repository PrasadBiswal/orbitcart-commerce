# ADR 0002: Checkout as an orchestrated saga over HTTP

- **Status:** Accepted
- **Date:** 2026-12-06

## Context

Placing an order touches six services (cart, inventory, payment, shipping, notification, reporting). There is
no distributed transaction across their databases, and the blueprint has no message broker.

## Decision

order-api orchestrates the checkout with synchronous HTTP calls and compensations:

```text
read cart → reserve stock (keyed by order id) → save order Pending → charge payment (keyed by order id)
  declined / payment down → release stock → PaymentFailed
  paid → Paid → commit stock, clear cart, create shipment, send email, record sale   (best effort)
cancel: Pending → release stock | Paid → refund (must succeed) → Cancelled
```

Safety mechanisms:

| Risk | Mitigation |
|---|---|
| Retried POST charges twice | Retries only for GET (resilience handler); payments, reservations and shipments are unique per order id, so a repeat returns the first result |
| Checkout dies after reserving stock | Reservations expire after 15 minutes and are released by a background worker |
| Two buyers race for the last unit | `rowversion` on stock rows → the loser gets 409 and can retry |
| Caller disconnects mid-payment | Steps after the order is saved ignore request cancellation |
| Side services down after payment | Shipment, email, cart clear and reporting are best effort; the paid order is never undone |

The user's JWT is forwarded on every downstream call, so each service authorises the same end user.

## Consequences

- Simple to follow and test (every branch is covered by order-api tests with a fake downstream).
- Known gaps, to close with a broker or transactional outbox later:
  - If the stock commit fails after payment, the reservation can expire and release units that were sold.
  - Best-effort steps that fail (e.g. reporting) are logged but not retried automatically.
  - Internal endpoints (`/api/events/*`, notifications) accept any authenticated caller; in the cluster they must
    be limited to order-api with NetworkPolicies, or with service-to-service tokens.
  - Cancelling a paid order refunds the money but does not return stock to inventory.
