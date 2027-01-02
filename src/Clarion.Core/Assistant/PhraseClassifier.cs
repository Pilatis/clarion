using System.Numerics;
using System.Runtime.InteropServices;

namespace Clarion.Core.Assistant;

/// <summary>
/// A parte que "aprende": treina com as frases da base, na hora em que o chat abre, quanto cada palavra
/// puxa para cada assunto. Assim "congelar as atualizações" vai para atualizações, não para "travado",
/// mesmo sem nenhuma frase igual na base. É uma regressão logística comum: pequena, roda no próprio PC
/// em uma fração de segundo e dá sempre o mesmo resultado.
/// </summary>
internal sealed class PhraseClassifier
{
    private const int Epochs = 30;
    private const float Rate = 1f;
    private const float Decay = 2e-5f;

    /// <summary>O quanto as palavras comuns ("como", "meu", "não") contam ao lado das tags.</summary>
    private const double WordWeight = 0.5;

    private readonly Dictionary<string, int> _features = new(StringComparer.Ordinal);
    private readonly double[] _rarity;
    private readonly float[][] _weights;
    private readonly int _classes;

    /// <param name="examples">As frases e o número do assunto de cada uma.</param>
    /// <param name="classes">Quantos assuntos existem.</param>
    public PhraseClassifier(IReadOnlyList<(Phrase Phrase, int Class)> examples, int classes)
    {
        _classes = classes;
        var raw = examples.Select(e => Features(e.Phrase).ToList()).ToList();
        foreach (var (name, _) in raw.SelectMany(r => r))
        {
            _features.TryAdd(name, _features.Count);
        }

        _rarity = new double[_features.Count];
        foreach (var (name, _) in raw.SelectMany(r => r))
        {
            _rarity[_features[name]]++;
        }

        for (var i = 0; i < _rarity.Length; i++)
        {
            _rarity[i] = 1 + Math.Log((1.0 + examples.Count) / (1 + _rarity[i]));
        }

        _weights = [.. _rarity.Select(_ => new float[classes])];
        Train([.. raw.Zip(examples, (r, e) => (Vector(r), e.Class))]);
    }

    /// <summary>A chance de cada assunto, somando 1.</summary>
    public float[] Predict(Phrase phrase)
    {
        var scores = new float[_classes];
        Softmax(Vector(Features(phrase)), scores);
        return scores;
    }

    private static IEnumerable<(string Name, double Weight)> Features(Phrase phrase) => phrase.Tags
        .Select(t => (t.Name, t.Weight))
        .Concat(phrase.Words.Distinct(StringComparer.Ordinal).Select(w => (" " + w, WordWeight)));

    private void Train(((int Feature, float Value)[] Input, int Class)[] examples)
    {
        var order = Enumerable.Range(0, examples.Length).ToArray();
        var random = new Random(7);
        var scores = new float[_classes];
        for (var epoch = 0; epoch < Epochs; epoch++)
        {
            random.Shuffle(order);
            var rate = Rate * (1 - ((float)epoch / Epochs));
            foreach (var index in order)
            {
                var (input, target) = examples[index];
                Softmax(input, scores);
                scores[target] -= 1;
                foreach (var (feature, value) in input)
                {
                    AddScaled(_weights[feature], scores, -rate * value, 1 - (rate * Decay));
                }
            }
        }
    }

    private void Softmax((int Feature, float Value)[] input, float[] scores)
    {
        Array.Clear(scores);
        foreach (var (feature, value) in input)
        {
            AddScaled(scores, _weights[feature], value, 1);
        }

        var max = scores.Max();
        var sum = 0f;
        for (var i = 0; i < scores.Length; i++)
        {
            sum += scores[i] = MathF.Exp(scores[i] - max);
        }

        for (var i = 0; i < scores.Length; i++)
        {
            scores[i] /= sum;
        }
    }

    private (int Feature, float Value)[] Vector(IEnumerable<(string Name, double Weight)> features)
    {
        var known = features.Where(f => _features.ContainsKey(f.Name))
            .Select(f => (Feature: _features[f.Name], Value: f.Weight * _rarity[_features[f.Name]])).ToList();
        var length = Math.Sqrt(known.Sum(f => f.Value * f.Value));
        return [.. known.Select(f => (f.Feature, (float)(f.Value / length)))];
    }

    /// <summary>target = target * keep + source * scale, em blocos.</summary>
    private static void AddScaled(float[] target, float[] source, float scale, float keep)
    {
        var to = MemoryMarshal.Cast<float, Vector<float>>(target.AsSpan());
        var from = MemoryMarshal.Cast<float, Vector<float>>(source);
        for (var i = 0; i < to.Length; i++)
        {
            to[i] = (to[i] * keep) + (from[i] * scale);
        }

        for (var i = to.Length * Vector<float>.Count; i < target.Length; i++)
        {
            target[i] = (target[i] * keep) + (source[i] * scale);
        }
    }
}
