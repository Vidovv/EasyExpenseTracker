using System.Globalization;
using System.Text.RegularExpressions;

using Microsoft.VisualBasic.FileIO;

namespace EasyExpenseTracker.Web.Import
{
    public sealed record BankOperationDraft(
        DateOnly Date,
        string Description,
        string BankCategory,
        decimal Amount,
        string Currency);

    public static class BankCsvReader
    {
        public const int MaxOperations = 5000;

        private static readonly string[] Header =
            ["#Data operacji", "#Opis operacji", "#Rachunek", "#Kategoria", "#Kwota"];

        private static readonly CultureInfo PolishCulture = CultureInfo.GetCultureInfo("pl-PL");

        private static readonly Regex PlnAmount = new(
            @"\A(?<number>[+-]?(?:[0-9]+|[0-9]{1,3}(?: [0-9]{3})+),[0-9]{2}) PLN\z",
            RegexOptions.NonBacktracking);

        public static IReadOnlyList<BankOperationDraft> Read(TextReader source)
        {
            using var parser = new TextFieldParser(source)
            {
                TextFieldType = FieldType.Delimited,
                HasFieldsEnclosedInQuotes = true
            };
            parser.SetDelimiters(";");

            var header = ReadFields(parser);
            while (header is not null && !header.SequenceEqual(Header))
                header = ReadFields(parser);

            if (header is null)
                throw new InvalidDataException("Nie znaleziono nagłówka tabeli operacji.");

            var operations = new List<BankOperationDraft>();
            while (ReadFields(parser) is { } fields)
            {
                if (fields.All(string.IsNullOrWhiteSpace))
                    continue;

                if (operations.Count >= MaxOperations)
                    throw new InvalidDataException($"Plik może zawierać maksymalnie {MaxOperations} operacji.");

                operations.Add(ParseOperation(fields, operations.Count + 1));
            }

            if (operations.Count == 0)
                throw new InvalidDataException("Wyciąg nie zawiera operacji.");

            return operations;
        }

        private static BankOperationDraft ParseOperation(string[] fields, int number)
        {
            if (fields.Length != 5)
                throw new InvalidDataException($"Operacja {number} powinna mieć pięć kolumn.");

            if (!DateOnly.TryParseExact(fields[0], "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var date))
                throw new InvalidDataException($"Operacja {number} ma niepoprawną datę.");

            if (string.IsNullOrWhiteSpace(fields[1]))
                throw new InvalidDataException($"Operacja {number} ma pusty opis.");

            var amountText = fields[4].Replace('\u00A0', ' ').Replace('\u202F', ' ');
            var match = PlnAmount.Match(amountText);
            const NumberStyles style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;

            if (!match.Success
                || !decimal.TryParse(match.Groups["number"].Value.Replace(" ", ""), style,
                    PolishCulture, out var amount)
                || Math.Abs(amount) > 9_999_999_999.99m)
                throw new InvalidDataException($"Operacja {number} ma niepoprawną kwotę w PLN.");

            return new BankOperationDraft(date, fields[1], fields[3], amount, "PLN");
        }

        private static string[]? ReadFields(TextFieldParser parser)
        {
            try
            {
                return parser.ReadFields();
            }
            catch (MalformedLineException)
            {
                throw new InvalidDataException(
                    $"Niepoprawna struktura CSV w okolicy wiersza {parser.ErrorLineNumber}.");
            }
        }
    }
}
