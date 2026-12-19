using System.Text;

namespace Poc01;

internal static class SqlSample
{
    /// <summary>Gera um script SQL sintético com aproximadamente o tamanho pedido.</summary>
    public static string Generate(int megabytes)
    {
        var sb = new StringBuilder(megabytes * 1024 * 1024 + 256);
        var i = 0;
        while (sb.Length < megabytes * 1024 * 1024)
        {
            sb.Append("SELECT c").Append(i).Append(".id, c").Append(i).Append(".name, COUNT(*) AS total FROM customers c")
              .Append(i).Append(" JOIN orders o").Append(i).Append(" ON o").Append(i).Append(".customer_id = c").Append(i)
              .Append(".id WHERE o").Append(i).Append(".status = 'açaí ç ã é' AND c").Append(i).Append(".id > ").Append(i)
              .Append(" GROUP BY c").Append(i).Append(".id, c").Append(i).Append(".name; -- linha ").Append(i).Append('\n');
            i++;
        }
        return sb.ToString();
    }

    public static string[] Completions(int count)
    {
        var items = new string[count];
        for (var i = 0; i < count; i++) items[i] = "table_" + i.ToString("D5");
        return items;
    }
}
