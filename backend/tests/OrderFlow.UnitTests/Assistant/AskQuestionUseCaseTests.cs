using System.Globalization;
using Microsoft.Extensions.Logging.Abstractions;
using OrderFlow.Core.Modules.Assistant.Application;
using OrderFlow.Core.Modules.Assistant.Application.Abstractions;
using OrderFlow.Core.Modules.Orders.Contracts;

namespace OrderFlow.UnitTests.Assistant;

public sealed class AskQuestionUseCaseTests
{
    private const string Today = """{"period":"Today"}""";

    private readonly FakeModel _model = new();
    private readonly FakeAnalytics _orders = new();
    private DateTimeOffset _now = new(2026, 12, 16, 15, 0, 0, TimeSpan.Zero);
    private TimeSpan _timeout = TimeSpan.FromSeconds(20);

    public static TheoryData<string, string, QueryResult, string> Queries => new()
    {
        {
            "count_created_orders", Today, new QueryResult.CreatedOrders(Period.Today, 1234),
            "Pedidos criados hoje: 1.234."
        },
        {
            "count_orders_by_status", "{}", new QueryResult.OrdersByStatus(1, 2, 3),
            "Pedidos agora em cada status: Pendente 1, Processando 2, Finalizado 3."
        },
        {
            "get_average_approval_time", """{"period":"AllTime"}""",
            new QueryResult.ApprovalTime(Period.AllTime, 4, 5.03m),
            "Tempo médio de aprovação dos pedidos finalizados em todo o período: 5,03 segundos. Pedidos considerados: 4."
        },
        {
            "get_completed_orders_total", """{"period":"ThisMonth"}""",
            new QueryResult.CompletedTotal(Period.ThisMonth, 12, 2398.80m),
            "Valor total dos pedidos finalizados neste mês: R$ 2.398,80. Quantidade: 12."
        },
    };

    public static TheoryData<string?, string> InvalidQuestions => new()
    {
        { null, "Informe a pergunta como texto." },
        { "", "A pergunta não pode ficar em branco." },
        { " \n ", "A pergunta não pode ficar em branco." },
        { new string('a', 301), "A pergunta deve ter no máximo 300 caracteres." },
    };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(Queries))]
    public async Task Each_query_gives_its_result_to_the_user_and_to_the_model(
        string name, string arguments, QueryResult data, string described)
    {
        _model.Calls = [new ToolCall("call-1", name, arguments)];

        var answer = (await AskAsync()).Should().BeOfType<AskQuestionResult.Answered>().Which;

        answer.Text.Should().Be(FakeModel.Answer);
        answer.Data.Should().Equal(data);
        _model.Outcomes.Should().Equal(new ToolOutcome(_model.Calls[0], described));
    }

    [Fact]
    public async Task Without_orders_there_is_no_average()
    {
        _orders.Time = new ApprovalTime(0, null);
        _model.Calls = [new ToolCall("call-1", "get_average_approval_time", Today)];

        var answer = (await AskAsync()).Should().BeOfType<AskQuestionResult.Answered>().Which;

        answer.Data.Should().Equal(new QueryResult.ApprovalTime(Period.Today, 0, null));
        _model.Outcomes!.Single().Result.Should().Be(
            "Não há pedidos finalizados hoje para calcular o tempo médio de aprovação.");
    }

    [Theory]
    [InlineData(59.99, "59,99 segundos")]
    [InlineData(60, "1 min 0 s")]
    [InlineData(3725.4, "1 h 2 min 5 s")]
    [InlineData(100_000, "27 h 46 min 40 s")]
    public async Task Long_averages_are_described_in_minutes_and_hours(double seconds, string described)
    {
        _orders.Time = new ApprovalTime(1, TimeSpan.FromSeconds(seconds));
        _model.Calls = [new ToolCall("call-1", "get_average_approval_time", Today)];

        await AskAsync();

        _model.Outcomes!.Single().Result.Should().Contain($": {described}.");
    }

    [Fact]
    public async Task Without_a_query_the_text_of_the_model_is_discarded()
    {
        var answer = (await AskAsync()).Should().BeOfType<AskQuestionResult.Answered>().Which;

        answer.Text.Should().StartWith("Não consigo responder a essa pergunta.");
        answer.Data.Should().BeEmpty();
        _model.Outcomes.Should().BeNull("the model is not called again");
    }

    [Fact]
    public async Task A_repeated_query_runs_once_and_answers_every_call()
    {
        _model.Calls =
        [
            new ToolCall("call-1", "count_created_orders", Today),
            new ToolCall("call-2", "count_created_orders", """{ "period": "Today" }"""),
            new ToolCall("call-3", "count_created_orders", """{"period":"AllTime"}"""),
        ];

        var answer = (await AskAsync()).Should().BeOfType<AskQuestionResult.Answered>().Which;

        answer.Data.Should().HaveCount(2);
        _orders.Ranges.Should().HaveCount(2);
        _model.Outcomes!.Select(outcome => outcome.Call.Id).Should().Equal("call-1", "call-2", "call-3");
    }

    [Theory]
    [InlineData("delete_orders", "{}")]
    [InlineData("COUNT_CREATED_ORDERS", Today)]
    [InlineData("count_created_orders", "")]
    [InlineData("count_created_orders", "[]")]
    [InlineData("count_created_orders", "{}")]
    [InlineData("count_created_orders", """{"period":"Yesterday"}""")]
    [InlineData("count_created_orders", """{"period":"0"}""")]
    [InlineData("count_created_orders", """{"period":0}""")]
    [InlineData("count_created_orders", """{"period":"Today","customer":"Maria"}""")]
    [InlineData("count_orders_by_status", """{"sql":"DROP TABLE orders"}""")]
    public async Task Nothing_runs_if_a_call_is_not_a_known_query(string name, string arguments)
    {
        _model.Calls =
        [
            new ToolCall("call-1", "count_created_orders", Today),
            new ToolCall("call-2", name, arguments),
        ];

        (await AskAsync()).Should().BeOfType<AskQuestionResult.Failed>();

        _orders.Ranges.Should().BeEmpty();
    }

    // São Paulo is three hours behind UTC.
    [Theory]
    [InlineData("2026-12-16T02:59:59Z", Today, "2026-12-15T03:00:00Z", "2026-12-16T03:00:00Z")]
    [InlineData("2026-12-16T03:00:00Z", Today, "2026-12-16T03:00:00Z", "2026-12-17T03:00:00Z")]
    [InlineData("2027-01-01T02:59:59Z", """{"period":"ThisMonth"}""", "2026-12-01T03:00:00Z", "2027-01-01T03:00:00Z")]
    [InlineData("2027-01-01T03:00:00Z", """{"period":"ThisMonth"}""", "2027-01-01T03:00:00Z", "2027-02-01T03:00:00Z")]
    [InlineData("2026-12-16T15:00:00Z", """{"period":"AllTime"}""", null, null)]
    public async Task Periods_follow_the_calendar_of_Sao_Paulo(string now, string arguments, string? start, string? end)
    {
        _now = Parse(now)!.Value;
        _model.Calls = [new ToolCall("call-1", "count_created_orders", arguments)];

        await AskAsync();

        var range = _orders.Ranges.Should().ContainSingle().Subject;
        range.Should().Be(new InstantRange(Parse(start), Parse(end)));
        // The database driver refuses any other offset.
        (range.Start?.Offset ?? TimeSpan.Zero).Should().Be(TimeSpan.Zero);

        static DateTimeOffset? Parse(string? text) =>
            text is null ? null : DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);
    }

    [Theory]
    [MemberData(nameof(InvalidQuestions))]
    public async Task Invalid_question_does_not_reach_the_model(string? question, string error)
    {
        (await AskAsync(question)).Should().Be(new AskQuestionResult.Invalid(error));

        _model.Request.Should().BeNull();
    }

    [Fact]
    public async Task Question_at_the_limit_is_sent_without_the_spaces_around_it()
    {
        var question = string.Concat(Enumerable.Repeat("\U0001F600", 300));

        (await AskAsync($" {question}\n")).Should().BeOfType<AskQuestionResult.Answered>();

        _model.Request!.Question.Should().Be(question);
    }

    [Fact]
    public async Task Without_a_model_the_assistant_is_unavailable()
    {
        var useCase = CreateUseCase(model: null);

        useCase.IsAvailable.Should().BeFalse();
        (await useCase.ExecuteAsync("Quantos pedidos temos hoje?", Cancellation))
            .Should().BeOfType<AskQuestionResult.Unavailable>();
    }

    [Fact]
    public async Task Failure_of_the_model_is_reported()
    {
        _model.Failure = new LanguageModelException("out of order");

        (await AskAsync()).Should().BeOfType<AskQuestionResult.Failed>();
    }

    [Fact]
    public async Task Failure_of_the_database_is_not_taken_for_one_of_the_model()
    {
        _orders.Failure = new InvalidOperationException("The database is down.");
        _model.Calls = [new ToolCall("call-1", "count_created_orders", Today)];

        var ask = () => AskAsync();

        await ask.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Slow_model_is_abandoned()
    {
        _timeout = TimeSpan.FromMilliseconds(50);
        _model.Hangs = true;

        (await AskAsync()).Should().BeOfType<AskQuestionResult.TimedOut>();
    }

    [Fact]
    public async Task Cancellation_by_the_user_is_not_a_timeout()
    {
        _model.Hangs = true;
        using var user = new CancellationTokenSource(50);

        var ask = () => CreateUseCase(_model).ExecuteAsync("Quantos pedidos temos hoje?", user.Token);

        await ask.Should().ThrowAsync<OperationCanceledException>();
    }

    private Task<AskQuestionResult> AskAsync(string? question = "Quantos pedidos temos hoje?") =>
        CreateUseCase(_model).ExecuteAsync(question, Cancellation);

    private AskQuestionUseCase CreateUseCase(ILanguageModel? model) => new(
        _orders,
        new Clock(_now),
        new AssistantSettings(_timeout),
        NullLogger<AskQuestionUseCase>.Instance,
        model);

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeModel : ILanguageModel
    {
        public const string Answer = "Resposta do modelo.";

        public IReadOnlyList<ToolCall> Calls { get; set; } = [];

        public Exception? Failure { get; set; }

        public bool Hangs { get; set; }

        public ModelRequest? Request { get; private set; }

        public IReadOnlyList<ToolOutcome>? Outcomes { get; private set; }

        public async Task<IReadOnlyList<ToolCall>> ChooseToolsAsync(
            ModelRequest request, CancellationToken cancellationToken)
        {
            Request = request;
            if (Hangs)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            return Failure is null ? Calls : throw Failure;
        }

        public Task<string> WriteAnswerAsync(
            ModelRequest request, IReadOnlyList<ToolOutcome> outcomes, CancellationToken cancellationToken)
        {
            Outcomes = outcomes;
            return Task.FromResult(Answer);
        }
    }

    private sealed class FakeAnalytics : IOrderAnalytics
    {
        public List<InstantRange> Ranges { get; } = [];

        public ApprovalTime Time { get; set; } = new(4, TimeSpan.FromSeconds(5.0349));

        public Exception? Failure { get; set; }

        public Task<int> CountCreatedAsync(InstantRange range, CancellationToken cancellationToken) =>
            Return(range, 1234);

        public Task<OrderCounts> CountByStatusAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new OrderCounts(1, 2, 3));

        public Task<ApprovalTime> GetApprovalTimeAsync(InstantRange range, CancellationToken cancellationToken) =>
            Return(range, Time);

        public Task<CompletedTotal> GetCompletedTotalAsync(InstantRange range, CancellationToken cancellationToken) =>
            Return(range, new CompletedTotal(12, 2398.80m));

        private Task<T> Return<T>(InstantRange range, T result)
        {
            Ranges.Add(range);
            return Failure is null ? Task.FromResult(result) : Task.FromException<T>(Failure);
        }
    }
}
