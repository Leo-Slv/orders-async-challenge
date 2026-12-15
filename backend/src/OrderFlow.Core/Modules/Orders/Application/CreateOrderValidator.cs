using OrderFlow.Core.Modules.Orders.Domain;

namespace OrderFlow.Core.Modules.Orders.Application;

internal static class CreateOrderValidator
{
    /// <summary>Returns the messages of every invalid field, ready to be shown to the user.</summary>
    public static IReadOnlyDictionary<string, string[]> Validate(CreateOrderCommand command)
    {
        var errors = new Dictionary<string, string[]>();
        Add("customer", CheckText(command.Customer, "cliente"));
        Add("product", CheckText(command.Product, "produto"));
        Add("amount", CheckAmount(command.Amount));

        return errors;

        void Add(string field, string? error)
        {
            if (error is not null)
            {
                errors[field] = [error];
            }
        }
    }

    private static string? CheckText(string? value, string label)
    {
        if (value is null)
        {
            return $"Informe o {label} como texto.";
        }

        var text = value.Trim();
        if (text.Length == 0)
        {
            return $"O {label} não pode ficar em branco.";
        }

        if (Order.CountCharacters(text) > Order.MaxTextLength)
        {
            return $"O {label} deve ter no máximo {Order.MaxTextLength} caracteres.";
        }

        return text.Any(char.IsControl) ? $"O {label} não pode ter caracteres de controle." : null;
    }

    private static string? CheckAmount(decimal? value) => value switch
    {
        null => "Informe o valor como número, com no máximo duas casas decimais.",
        <= 0 => "O valor deve ser maior que zero.",
        > Order.MaxAmount => "O valor deve ser de no máximo 999.999.999,99.",
        { } amount when decimal.Round(amount, Order.AmountDecimals) != amount =>
            "O valor deve ter no máximo duas casas decimais.",
        _ => null,
    };
}
