using System.Text.Json;
using System.Text.Json.Serialization;

namespace JuroAbusivo.Core;

public static class Json
{
    /// <summary>Opções padrão do projeto: snake_case nas propriedades e nos enums.</summary>
    public static JsonSerializerOptions Opcoes { get; } = Criar();

    public static JsonSerializerOptions Criar()
    {
        var o = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            WriteIndented = true,
        };
        o.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower));
        return o;
    }
}
