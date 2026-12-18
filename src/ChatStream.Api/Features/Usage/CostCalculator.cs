using ChatStream.Api.Features.Llm;

namespace ChatStream.Api.Features.Usage;

/// <summary>
/// Spec <c>usage-tracking</c>: coste = (entrada × precio entrada + salida × precio salida) / 1 000 000 USD,
/// con los precios del modelo en el momento de la respuesta, redondeado a 6 decimales.
/// </summary>
public static class CostCalculator
{
    public const int Decimals = 6;

    /// <summary>Null si falta alguno de los dos recuentos: consumo "desconocido", no suma coste.</summary>
    public static decimal? Calculate(int? inputTokens, int? outputTokens, LlmModel model) =>
        Calculate(inputTokens, outputTokens, model.InputPricePerMillion, model.OutputPricePerMillion);

    public static decimal? Calculate(int? inputTokens, int? outputTokens, decimal inputPricePerMillion, decimal outputPricePerMillion)
    {
        if (inputTokens is not { } input || outputTokens is not { } output)
            return null;

        var cost = (input * inputPricePerMillion + output * outputPricePerMillion) / 1_000_000m;
        return Math.Round(cost, Decimals, MidpointRounding.AwayFromZero);
    }
}
