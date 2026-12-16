using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using OrderFlow.Core.Modules.Orders.Domain;

namespace OrderFlow.Api.Modules.Orders.Presentation;

/// <summary>Documents the request body, whose types and limits the generator cannot infer.</summary>
internal static class CreateOrderRequestSchema
{
    public static OpenApiOptions AddCreateOrderRequest(this OpenApiOptions options)
    {
        options.AddSchemaTransformer((schema, context, _) =>
        {
            if (context.JsonTypeInfo.Type == typeof(CreateOrderRequest))
            {
                Describe(schema);
            }

            return Task.CompletedTask;
        });

        // The actions accept a missing body only to answer it with 400, so the generator takes it as optional.
        return options.AddOperationTransformer((operation, _, _) =>
        {
            if (operation.RequestBody is OpenApiRequestBody body)
            {
                body.Required = true;
            }

            return Task.CompletedTask;
        });
    }

    private static void Describe(OpenApiSchema schema)
    {
        schema.Type = JsonSchemaType.Object;
        schema.Properties = new Dictionary<string, IOpenApiSchema>
        {
            ["customer"] = Text(),
            ["product"] = Text(),
            ["amount"] = new OpenApiSchema
            {
                Type = JsonSchemaType.Number,
                Format = "double",
                Description = "Valor em BRL, com no máximo duas casas decimais.",
                ExclusiveMinimum = "0",
                Maximum = Order.MaxAmount.ToString(CultureInfo.InvariantCulture),
            },
        };
        schema.Required = new HashSet<string>(schema.Properties.Keys);
        schema.Examples =
        [
            new JsonObject
            {
                ["customer"] = "Maria Silva",
                ["product"] = "Teclado",
                ["amount"] = 199.90m,
            },
        ];
    }

    private static OpenApiSchema Text() => new()
    {
        Type = JsonSchemaType.String,
        MinLength = 1,
        MaxLength = Order.MaxTextLength,
    };
}
