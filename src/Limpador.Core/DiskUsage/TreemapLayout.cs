namespace Limpador.Core.DiskUsage;

/// <summary>Um retângulo do mapa, na mesma ordem dos valores recebidos.</summary>
public readonly record struct TreemapRect(double X, double Y, double Width, double Height)
{
    public double Area => Width * Height;
}

/// <summary>
/// Layout "squarified" (Bruls, Huijsing e van Wijk): divide um retângulo em blocos com
/// área proporcional a cada valor, tentando deixar os blocos o mais quadrados possível.
/// </summary>
public static class TreemapLayout
{
    /// <param name="values">Valores em ordem decrescente (os não positivos ganham área zero).</param>
    /// <param name="bounds">Retângulo a ser dividido.</param>
    public static IReadOnlyList<TreemapRect> Squarify(IReadOnlyList<double> values, TreemapRect bounds)
    {
        ArgumentNullException.ThrowIfNull(values);
        var result = new TreemapRect[values.Count];
        var total = values.Where(v => v > 0).Sum();
        if (total <= 0 || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return result;
        }

        // Escala os valores para área em pixels.
        var scale = bounds.Area / total;
        var areas = values.Select(v => Math.Max(0, v) * scale).ToArray();

        var free = bounds;
        var start = 0;
        while (start < areas.Length && areas[start] > 0)
        {
            var side = Math.Min(free.Width, free.Height);
            var end = start + 1;
            var worst = Worst(areas, start, end, side);
            while (end < areas.Length && areas[end] > 0)
            {
                var next = Worst(areas, start, end + 1, side);
                if (next > worst)
                {
                    break;
                }

                worst = next;
                end++;
            }

            free = PlaceRow(areas, start, end, free, result);
            start = end;
        }

        return result;
    }

    private static double Worst(double[] areas, int start, int end, double side)
    {
        double sum = 0, max = 0, min = double.MaxValue;
        for (var i = start; i < end; i++)
        {
            sum += areas[i];
            max = Math.Max(max, areas[i]);
            min = Math.Min(min, areas[i]);
        }

        var s2 = side * side;
        var sum2 = sum * sum;
        return Math.Max(s2 * max / sum2, sum2 / (s2 * min));
    }

    private static TreemapRect PlaceRow(double[] areas, int start, int end, TreemapRect free, TreemapRect[] result)
    {
        var sum = 0.0;
        for (var i = start; i < end; i++)
        {
            sum += areas[i];
        }

        if (free.Width >= free.Height)
        {
            // Coluna na esquerda.
            var width = sum / free.Height;
            var y = free.Y;
            for (var i = start; i < end; i++)
            {
                var height = areas[i] / width;
                result[i] = new TreemapRect(free.X, y, width, height);
                y += height;
            }

            return new TreemapRect(free.X + width, free.Y, Math.Max(0, free.Width - width), free.Height);
        }
        else
        {
            // Linha em cima.
            var height = sum / free.Width;
            var x = free.X;
            for (var i = start; i < end; i++)
            {
                var width = areas[i] / height;
                result[i] = new TreemapRect(x, free.Y, width, height);
                x += width;
            }

            return new TreemapRect(free.X, free.Y + height, free.Width, Math.Max(0, free.Height - height));
        }
    }
}
