namespace Local133.Domain.Alerts;

/// <summary>
/// Cuenta eventos en una ventana de tiempo que se recorre (A1, A3 y firmas inválidas de A2, 9.3). Guarda solo los
/// instantes dentro de <see cref="Retention"/>. No es seguro entre hilos: quien lo usa toma su candado.
/// </summary>
public sealed class SlidingWindowCounter
{
    /// <summary>Tope de instantes guardados: con miles de fallas por minuto basta saber que pasó el umbral.</summary>
    public const int MaxEntries = 10_000;

    private readonly Queue<DateTimeOffset> entries = new();

    public SlidingWindowCounter(TimeSpan retention)
    {
        if (retention <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(retention));
        }

        Retention = retention;
    }

    /// <summary>La ventana más larga que se va a consultar.</summary>
    public TimeSpan Retention { get; }

    public void Record(DateTimeOffset now)
    {
        Prune(now);
        if (entries.Count >= MaxEntries)
        {
            entries.Dequeue();
        }

        entries.Enqueue(now);
    }

    /// <summary>Eventos en <c>(now - window, now]</c>.</summary>
    public int CountSince(DateTimeOffset now, TimeSpan window)
    {
        Prune(now);
        var from = now - window;
        return entries.Count(e => e > from && e <= now);
    }

    public void Clear() => entries.Clear();

    private void Prune(DateTimeOffset now)
    {
        var limit = now - Retention;
        while (entries.Count > 0 && entries.Peek() <= limit)
        {
            entries.Dequeue();
        }
    }
}
