namespace Local133.Domain.Waitlist;

/// <summary>Estatus de una persona en la lista de espera (7.1).</summary>
public enum WaitlistStatus
{
    /// <summary>Anotada, sin invitación vigente.</summary>
    Pending,

    /// <summary>Tiene una invitación (puede estar vencida: el admin la reenvía o la revoca).</summary>
    Invited,

    /// <summary>Ya creó su cuenta con la invitación.</summary>
    Registered,

    /// <summary>El admin la descartó.</summary>
    Discarded,
}
