using System.Net;
using System.Net.Http.Headers;
using System.Text;
using OrderFlow.IntegrationTests.Api;

namespace OrderFlow.IntegrationTests.Orders;

/// <summary>Comparing whole bodies also proves that no internal detail is in them.</summary>
public sealed class ErrorResponseTests(PostgresServer postgres)
{
    public const string InternalError =
        """{"title":"Ocorreu um erro inesperado.","status":500,"code":"internal_error"}""";

    private const string InvalidBody =
        """{"title":"Dados inválidos.","status":400,"detail":"O corpo da requisição deve ser um objeto JSON válido.","code":"validation_error"}""";

    private const string InvalidId =
        """{"title":"Dados inválidos.","status":400,"code":"validation_error","errors":{"id":["O identificador deve ser um UUID."]}}""";

    private const string OrderNotFound =
        """{"title":"Pedido não encontrado.","status":404,"code":"order_not_found"}""";

    private const string NotFound = """{"title":"Endereço não encontrado.","status":404,"code":"not_found"}""";

    private const string MethodNotAllowed =
        """{"title":"Método não suportado neste endereço.","status":405,"code":"method_not_allowed"}""";

    private const string UnsupportedMediaType =
        """{"title":"O conteúdo deve ser enviado como JSON.","status":415,"code":"unsupported_media_type"}""";

    private const string UnknownOrder = "/orders/0193c8f2-7a1e-7c3b-9d54-2f6a8e1b0c47";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData("""{"customer":"a" "product":"b"}""")]
    [InlineData("""{"customer":"a","product":"b","amount":1,}""")]
    [InlineData("""{"customer":"a","product":"b","amount":01}""")]
    [InlineData("[]")]
    [InlineData("\"text\"")]
    [InlineData("""{"\ud83d":1}""")]
    public async Task Invalid_body(string body)
    {
        await using var api = await OrdersApi.StartAsync(postgres);

        using var response = await api.PostAsync(body);

        await AssertProblemAsync(response, 400, InvalidBody);
        (await api.CountRowsAsync()).Should().Be((0, 0, 0));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("text/plain")]
    public async Task Missing_body_is_invalid_whatever_the_content_type(string? contentType)
    {
        await using var api = await OrdersApi.StartAsync(postgres);

        using var response = await api.PostAsync([], contentType);

        await AssertProblemAsync(response, 400, InvalidBody);
    }

    [Fact]
    public async Task Text_that_is_not_utf8_is_invalid()
    {
        await using var api = await OrdersApi.StartAsync(postgres);
        byte[] body = [.. "{\"customer\":\""u8, 0xFF, .. "\",\"product\":\"b\",\"amount\":1}"u8];

        using var response = await api.PostAsync(body, "application/json");

        await AssertProblemAsync(
            response,
            400,
            """{"title":"Dados inválidos.","status":400,"code":"validation_error","errors":{"customer":["Informe o cliente como texto."]}}""");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("text/plain")]
    [InlineData("application/x-www-form-urlencoded")]
    [InlineData("application/json; charset=unknown")]
    public async Task Content_that_is_not_json(string? contentType)
    {
        await using var api = await OrdersApi.StartAsync(postgres);

        using var response = await api.PostAsync(
            Encoding.UTF8.GetBytes("""{"customer":"a","product":"b","amount":1}"""), contentType);

        await AssertProblemAsync(response, 415, UnsupportedMediaType);
        (await api.CountRowsAsync()).Should().Be((0, 0, 0));
    }

    [Theory]
    [InlineData("GET", "/orders/abc", 400, InvalidId)]
    [InlineData("GET", UnknownOrder, 404, OrderNotFound)]
    [InlineData("GET", "/", 404, NotFound)]
    [InlineData("GET", UnknownOrder + "/items", 404, NotFound)]
    [InlineData("DELETE", "/orders", 405, MethodNotAllowed)]
    [InlineData("PUT", UnknownOrder, 405, MethodNotAllowed)]
    public async Task Invalid_address_or_method(string method, string path, int status, string body)
    {
        await using var api = await OrdersApi.StartAsync(postgres);

        // The format of the errors does not depend on what the client accepts.
        foreach (var accept in new[] { "*/*", "text/html" })
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), path);
            request.Headers.Accept.Add(MediaTypeWithQualityHeaderValue.Parse(accept));
            using var response = await api.Client.SendAsync(request, Cancellation);

            await AssertProblemAsync(response, status, body);
        }
    }

    [Fact]
    public async Task Database_out_of_reach()
    {
        await using var api = new ApiFactory(postgresPort: 1, rabbitMqPort: 1);
        using var client = api.CreateClient();
        using var order = new StringContent(
            """{"customer":"a","product":"b","amount":1}""", Encoding.UTF8, "application/json");

        using var create = await client.PostAsync("/orders", order, Cancellation);
        using var list = await client.GetAsync("/orders", Cancellation);
        using var details = await client.GetAsync(UnknownOrder, Cancellation);

        await AssertProblemAsync(create, 500, InternalError);
        await AssertProblemAsync(list, 500, InternalError);
        await AssertProblemAsync(details, 500, InternalError);
    }

    [Fact]
    public async Task Body_refused_by_the_server_for_its_size()
    {
        // Only the real server has the limit of 30 MB; the in-memory one accepts anything.
        await using var api = new ApiFactory(postgresPort: 1, rabbitMqPort: 1);
        api.UseKestrel(port: 0);
        api.StartServer();
        using var client = api.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/orders")
        {
            Content = new ByteArrayContent(new byte[31_000_000]),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        // Lets the server answer before the body is sent.
        request.Headers.ExpectContinue = true;

        using var response = await client.SendAsync(request, Cancellation);

        await AssertProblemAsync(response, 400, InvalidBody);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, int status, string body)
    {
        (await response.Content.ReadAsStringAsync(Cancellation)).Should().Be(body);
        response.StatusCode.Should().Be((HttpStatusCode)status);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }
}
