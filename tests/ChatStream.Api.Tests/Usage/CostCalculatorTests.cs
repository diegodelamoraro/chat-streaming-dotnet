using ChatStream.Api.Features.Usage;

namespace ChatStream.Api.Tests.Usage;

/// <summary>Tarea 7.1 — Requirement: Cálculo de coste estimado.</summary>
public class CostCalculatorTests
{
    [Fact]
    public void Ejemplo_de_la_spec_1200_entrada_y_300_salida_a_2_y_10_dolares_cuesta_0_005400()
    {
        var cost = CostCalculator.Calculate(1_200, 300, 2m, 10m);

        Assert.Equal(0.005400m, cost);
    }

    [Theory]
    [InlineData(16, 4, "0.10", "0.50", "0.000004")]     // 0,0000036 → 6 decimales
    [InlineData(1, 0, "0.10", "0.50", "0")]             // 0,0000001 → 0
    [InlineData(5, 0, "0.10", "0.50", "0.000001")]      // 0,0000005 → se redondea hacia arriba
    [InlineData(0, 0, "4", "20", "0")]
    [InlineData(1_000_000, 1_000_000, "4", "20", "24")]
    [InlineData(123_456, 7_890, "4", "20", "0.651624")]
    public void Aplica_la_formula_y_redondea_a_6_decimales(int input, int output, string inPrice, string outPrice, string expected)
    {
        var cost = CostCalculator.Calculate(input, output, decimal.Parse(inPrice), decimal.Parse(outPrice));

        Assert.Equal(decimal.Parse(expected), cost);
        Assert.True(cost!.Value.Scale <= CostCalculator.Decimals);
    }

    [Theory]
    [InlineData(null, 300)]
    [InlineData(1_200, null)]
    [InlineData(null, null)]
    public void Sin_recuento_de_tokens_el_coste_es_desconocido(int? input, int? output)
    {
        Assert.Null(CostCalculator.Calculate(input, output, 2m, 10m));
    }
}
