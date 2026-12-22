namespace Doroti.Ui;

/// <summary>
/// Gives each contact of a view its own pointer identifier, as the pointer packet converter of
/// Flutter's engine does. Hosts pass on what the platform calls the pointer: a finger index, a
/// browser <c>pointerId</c>, or 1 for the mouse. The platform uses these again for the next contact,
/// but the gesture arena may still hold the previous one, for example between the taps of a double
/// tap.
/// </summary>
internal sealed class PointerContacts
{
    private readonly Dictionary<ulong, ulong> _contacts = [];

    /// <param name="packet">What the host sent. It is not changed.</param>
    /// <param name="next">Takes an identifier that no other contact has.</param>
    internal PointerDataPacket Identify(PointerDataPacket packet, Func<ulong> next)
    {
        var data = new PointerData[packet.data.Count];
        for (var index = 0; index < data.Length; index++)
        {
            var datum = packet.data[index];
            data[index] = datum with { pointerIdentifier = Identify(datum, next) };
        }
        return new(data);
    }

    /// <summary>The contact's identifier, or 0, which no contact has, when the device has none.</summary>
    private ulong Identify(in PointerData datum, Func<ulong> next)
    {
        // A scroll or scale signal carries a change as well, but it neither starts nor ends a contact.
        if (datum.signalKind is null or PointerSignalKind.none)
        {
            switch (datum.change)
            {
                // A second button of a mouse can arrive as another down. It is the same contact.
                case PointerChange.down or PointerChange.panZoomStart:
                    if (!_contacts.TryGetValue(datum.device, out var started))
                    {
                        _contacts[datum.device] = started = next();
                    }
                    return started;
                case PointerChange.up
                    or PointerChange.cancel
                    or PointerChange.remove
                    or PointerChange.panZoomEnd:
                    return _contacts.Remove(datum.device, out var ended) ? ended : 0;
            }
        }
        return _contacts.GetValueOrDefault(datum.device);
    }
}
