using System.Collections;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Orbitcart.BuildingBlocks.Validation;

public static class ValidationExtensions
{
    /// <summary>Validates the request body (DataAnnotations, nested objects and lists) and returns 400 with field errors.</summary>
    public static RouteHandlerBuilder WithValidation<TRequest>(this RouteHandlerBuilder builder)
        where TRequest : class
    {
        return builder
            .AddEndpointFilter(async (context, next) =>
            {
                var request = context.Arguments.OfType<TRequest>().FirstOrDefault();
                if (request is null)
                {
                    return TypedResults.Problem("A request body is required.", statusCode: StatusCodes.Status400BadRequest);
                }

                var errors = ModelValidator.Validate(request);
                return errors.Count > 0 ? TypedResults.ValidationProblem(errors) : await next(context);
            })
            .ProducesValidationProblem();
    }
}

public static class ModelValidator
{
    private const int MaxDepth = 5;

    public static Dictionary<string, string[]> Validate(object model)
    {
        var errors = new Dictionary<string, List<string>>();
        ValidateObject(model, string.Empty, errors, 0);
        return errors.ToDictionary(e => e.Key, e => e.Value.ToArray());
    }

    private static void ValidateObject(object model, string prefix, Dictionary<string, List<string>> errors, int depth)
    {
        if (depth > MaxDepth)
        {
            return;
        }

        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);
        foreach (var result in results)
        {
            var members = result.MemberNames.Any() ? result.MemberNames : [string.Empty];
            foreach (var member in members)
            {
                Add(errors, Join(prefix, member), result.ErrorMessage ?? "The value is invalid.");
            }
        }

        foreach (var property in model.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length > 0 || property.PropertyType.IsValueType || property.PropertyType == typeof(string))
            {
                continue;
            }

            var value = property.GetValue(model);
            if (value is null)
            {
                continue;
            }

            var path = Join(prefix, property.Name);
            if (value is IEnumerable items)
            {
                var index = 0;
                foreach (var item in items)
                {
                    if (item is not null && IsOrbitcartModel(item.GetType()))
                    {
                        ValidateObject(item, $"{path}[{index}]", errors, depth + 1);
                    }

                    index++;
                }
            }
            else if (IsOrbitcartModel(value.GetType()))
            {
                ValidateObject(value, path, errors, depth + 1);
            }
        }
    }

    private static bool IsOrbitcartModel(Type type) =>
        type is { IsClass: true } && type != typeof(string) && type.Namespace?.StartsWith("Orbitcart", StringComparison.Ordinal) == true;

    private static string Join(string prefix, string member) =>
        string.IsNullOrEmpty(prefix) ? member : string.IsNullOrEmpty(member) ? prefix : $"{prefix}.{member}";

    private static void Add(Dictionary<string, List<string>> errors, string key, string message)
    {
        if (!errors.TryGetValue(key, out var list))
        {
            errors[key] = list = [];
        }

        list.Add(message);
    }
}

/// <summary>Rejects Guid.Empty (a missing GUID in JSON binds to all zeros).</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class NotEmptyGuidAttribute : ValidationAttribute
{
    public NotEmptyGuidAttribute() : base("The {0} field is required.")
    {
    }

    public override bool IsValid(object? value) => value is not Guid guid || guid != Guid.Empty;
}
