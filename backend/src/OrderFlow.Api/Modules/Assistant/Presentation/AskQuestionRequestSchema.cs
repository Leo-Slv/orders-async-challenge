using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using OrderFlow.Core.Modules.Assistant.Application;

namespace OrderFlow.Api.Modules.Assistant.Presentation;

/// <summary>Documents the request body, whose type and limits the generator cannot infer.</summary>
internal static class AskQuestionRequestSchema
{
    public static OpenApiOptions AddAskQuestionRequest(this OpenApiOptions options) =>
        options.AddSchemaTransformer((schema, context, _) =>
        {
            if (context.JsonTypeInfo.Type == typeof(AskQuestionRequest))
            {
                schema.Type = JsonSchemaType.Object;
                schema.Properties = new Dictionary<string, IOpenApiSchema>
                {
                    ["question"] = new OpenApiSchema
                    {
                        Type = JsonSchemaType.String,
                        MinLength = 1,
                        MaxLength = AskQuestionUseCase.MaxQuestionLength,
                    },
                };
                schema.Required = new HashSet<string>(schema.Properties.Keys);
                schema.Examples = [new JsonObject { ["question"] = "Quantos pedidos temos hoje?" }];
            }

            return Task.CompletedTask;
        });
}
