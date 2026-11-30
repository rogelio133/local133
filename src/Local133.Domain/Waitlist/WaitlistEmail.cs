namespace Local133.Domain.Waitlist;

/// <summary>Correo de la lista de espera y de la invitación: sin espacios en los extremos y en minúsculas.</summary>
public static class WaitlistEmail
{
    public const int MaxLength = 256;

    public static string Normalize(string? value) => (value ?? string.Empty).Trim().ToLowerInvariant();

    /// <summary>Mismo correo, sin importar mayúsculas ni espacios.</summary>
    public static bool AreSame(string? a, string? b) =>
        Normalize(a) is { Length: > 0 } left && left == Normalize(b);
}
