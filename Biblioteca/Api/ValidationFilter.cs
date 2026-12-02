using System.ComponentModel.DataAnnotations;
using System.Reflection;

namespace Biblioteca.Api;

// .NET 9 nu are builder.Services.AddValidation() (apare în .NET 10).
// Filtrul de mai jos face același lucru pentru Minimal API: verifică atributele
// DataAnnotations de pe parametrii record-urilor (NewBookDto, PriceDto) și
// întoarce 400 Bad Request cu detaliile erorilor (ValidationProblem).
public static class ValidationExtensions
{
    public static IServiceCollection AddValidation(this IServiceCollection services) => services;

    public static RouteGroupBuilder WithValidation(this RouteGroupBuilder group)
    {
        group.AddEndpointFilter(async (ctx, next) =>
        {
            var errors = new Dictionary<string, string[]>();
            foreach (var arg in ctx.Arguments)
            {
                if (arg is null) continue;
                var type = arg.GetType();
                if (!type.Name.EndsWith("Dto")) continue;
                Validate(arg, type, errors);
            }
            return errors.Count > 0 ? Results.ValidationProblem(errors) : await next(ctx);
        });
        return group;
    }

    private static void Validate(object obj, Type type, Dictionary<string, string[]> errors)
    {
        var ctor = type.GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();
        foreach (var p in ctor.GetParameters())
        {
            var prop = type.GetProperty(p.Name!, BindingFlags.Public | BindingFlags.Instance);
            if (prop is null) continue;
            var attrs = p.GetCustomAttributes<ValidationAttribute>()
                .Concat(prop.GetCustomAttributes<ValidationAttribute>());
            var value = prop.GetValue(obj);
            var ctx = new ValidationContext(obj) { MemberName = prop.Name, DisplayName = prop.Name };
            var msgs = attrs.Select(a => a.GetValidationResult(value, ctx))
                .Where(r => r != ValidationResult.Success)
                .Select(r => r!.ErrorMessage ?? "Invalid").ToArray();
            if (msgs.Length > 0) errors[prop.Name] = msgs;
        }
    }
}
