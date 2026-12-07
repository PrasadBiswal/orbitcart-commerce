using Microsoft.EntityFrameworkCore;

namespace Orbitcart.BuildingBlocks.Data;

public static class ModelConventions
{
    /// <summary>Shared schema conventions (see database/README.md): money is decimal(18,2), strings default to 256.</summary>
    public static void ApplyOrbitcartConventions(this ModelConfigurationBuilder configuration)
    {
        configuration.Properties<decimal>().HavePrecision(18, 2);
        configuration.Properties<string>().HaveMaxLength(256);
    }
}
