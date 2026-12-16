using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using OrderFlow.Core.Modules.Auth.Application;
using OrderFlow.Core.Modules.Auth.Domain;

namespace OrderFlow.Api.Modules.Auth.Presentation;

/// <summary>Documents the request bodies, whose types and limits the generator cannot infer.</summary>
internal static class AuthRequestSchemas
{
    public static OpenApiOptions AddAuthRequests(this OpenApiOptions options) =>
        options.AddSchemaTransformer((schema, context, _) =>
        {
            if (context.JsonTypeInfo.Type == typeof(RegisterRequest))
            {
                Describe(schema, new()
                {
                    ["name"] = Text(1, User.MaxNameLength),
                    ["email"] = Email(),
                    ["password"] = Text(
                        CredentialsValidator.MinPasswordLength, CredentialsValidator.MaxPasswordLength),
                });
                schema.Examples =
                [
                    new JsonObject
                    {
                        ["name"] = "Maria Silva",
                        ["email"] = "maria@example.com",
                        ["password"] = "uma senha de exemplo",
                    },
                ];
            }
            else if (context.JsonTypeInfo.Type == typeof(LoginRequest))
            {
                Describe(schema, new()
                {
                    ["email"] = Email(),
                    ["password"] = Text(1, CredentialsValidator.MaxPasswordLength),
                });
                schema.Examples =
                [
                    new JsonObject { ["email"] = "maria@example.com", ["password"] = "uma senha de exemplo" },
                ];
            }

            return Task.CompletedTask;
        });

    private static void Describe(OpenApiSchema schema, Dictionary<string, IOpenApiSchema> properties)
    {
        schema.Type = JsonSchemaType.Object;
        schema.Properties = properties;
        schema.Required = new HashSet<string>(properties.Keys);
    }

    private static OpenApiSchema Email()
    {
        var schema = Text(1, User.MaxEmailLength);
        schema.Format = "email";

        return schema;
    }

    private static OpenApiSchema Text(int minLength, int maxLength) => new()
    {
        Type = JsonSchemaType.String,
        MinLength = minLength,
        MaxLength = maxLength,
    };
}
