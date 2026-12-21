using EasyExpenseTracker.Web.Import;

namespace EasyExpenseTracker.UnitTests;

public class BankCsvReaderTests
{
    [Fact]
    public void Read_FindsHeaderAndReadsAmountsWithCurrency()
    {
        using var source = new StringReader("""
            Lista operacji testowych;;;;
            ;;;;
            #Data operacji;#Opis operacji;#Rachunek;#Kategoria;#Kwota
            2026-11-03;Wynagrodzenie;Test;Wpływy;3 200,00 PLN
            2026-11-05;"Zakupy; piątek";Test;Żywność;-1 234,56 PLN
            """);

        var operations = BankCsvReader.Read(source);

        Assert.Collection(operations,
            income => Assert.Equal(3200m, income.Amount),
            expense => Assert.Equal(
                new BankOperationDraft(
                    new DateOnly(2026, 11, 5), "Zakupy; piątek", "Żywność", -1234.56m, "PLN"),
                expense));
    }

    [Fact]
    public void Read_PreservesLongDescription()
    {
        var description = new string('a', 323);
        using var source = new StringReader(
            $"#Data operacji;#Opis operacji;#Rachunek;#Kategoria;#Kwota\n" +
            $"2026-11-05;{description};Test;Inne;-12,50 PLN");

        Assert.Equal(description, Assert.Single(BankCsvReader.Read(source)).Description);
    }

    [Fact]
    public void Read_EnforcesLimitBeforeBuildingThePreview()
    {
        const string header = "#Data operacji;#Opis operacji;#Rachunek;#Kategoria;#Kwota\n";
        const string row = "2026-11-05;Zakupy;Test;Inne;-12,50 PLN\n";
        var csv = header + string.Concat(Enumerable.Repeat(row, BankCsvReader.MaxOperations));
        using var valid = new StringReader(csv);
        Assert.Equal(BankCsvReader.MaxOperations, BankCsvReader.Read(valid).Count);
        using var oversized = new StringReader(csv + row);
        Assert.Throws<InvalidDataException>(() => BankCsvReader.Read(oversized));
    }

    [Theory]
    [InlineData("2026-02-30", "-12,50 PLN")]
    [InlineData("2026-11-05", "-12,501 PLN")]
    [InlineData("2026-11-05", "-12,50 EUR")]
    [InlineData("2026-11-05", "-12 34,56 PLN")]
    public void Read_RejectsInvalidDateOrAmount(string date, string amount)
    {
        using var source = new StringReader(
            $"#Data operacji;#Opis operacji;#Rachunek;#Kategoria;#Kwota\n" +
            $"{date};Zakupy;Test;Inne;{amount}");

        Assert.Throws<InvalidDataException>(() => BankCsvReader.Read(source));
    }
}
