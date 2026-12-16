using System.Globalization;

namespace OrderFlow.Core.Modules.Assistant.Application;

/// <summary>Writes the results for the model already formatted, so that it only has to copy the numbers.</summary>
internal static class ResultText
{
    // Not a culture, which the server may not have installed.
    private static readonly NumberFormatInfo Brazilian = new()
    {
        NumberDecimalSeparator = ",",
        NumberGroupSeparator = ".",
    };

    public static string Describe(QueryResult result) => result switch
    {
        QueryResult.CreatedOrders created =>
            $"Pedidos criados {Describe(created.Period)}: {Format(created.Count)}.",
        QueryResult.OrdersByStatus status =>
            $"Pedidos agora em cada status: Pendente {Format(status.Pending)}, "
            + $"Processando {Format(status.Processing)}, Finalizado {Format(status.Completed)}.",
        QueryResult.ApprovalTime { AverageSeconds: { } seconds } time =>
            $"Tempo médio de aprovação dos pedidos finalizados {Describe(time.Period)}: {FormatDuration(seconds)}. "
            + $"Pedidos considerados: {Format(time.Count)}.",
        QueryResult.ApprovalTime time =>
            $"Não há pedidos finalizados {Describe(time.Period)} para calcular o tempo médio de aprovação.",
        QueryResult.CompletedTotal completed =>
            $"Valor total dos pedidos finalizados {Describe(completed.Period)}: "
            + $"R$ {completed.Total.ToString("N2", Brazilian)}. Quantidade: {Format(completed.Count)}.",
        _ => throw new InvalidOperationException($"Unexpected result: {result.GetType().Name}."),
    };

    private static string Describe(Period period) => period switch
    {
        Period.Today => "hoje",
        Period.ThisMonth => "neste mês",
        Period.AllTime => "em todo o período",
        _ => throw new ArgumentOutOfRangeException(nameof(period)),
    };

    private static string Format(int count) => count.ToString("N0", Brazilian);

    private static string FormatDuration(decimal seconds)
    {
        if (seconds < 60)
        {
            return $"{seconds.ToString("0.##", Brazilian)} segundos";
        }

        var duration = TimeSpan.FromSeconds((double)decimal.Round(seconds));
        var hours = (int)duration.TotalHours;

        return hours > 0
            ? $"{Format(hours)} h {duration.Minutes} min {duration.Seconds} s"
            : $"{duration.Minutes} min {duration.Seconds} s";
    }
}
