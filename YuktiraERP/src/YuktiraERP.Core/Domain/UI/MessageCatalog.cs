namespace YuktiraERP.Core.Domain.UI;

/// <summary>SAP-style message types for the status bar (T9).</summary>
public enum MessageType
{
    Success,
    Info,
    Warning,
    Error,
    Abort
}

/// <summary>One status-bar message: type, number, formatted text and an optional help key.</summary>
public record ErpMessage(MessageType Type, int Number, string Text, string? HelpKey = null)
{
    public string Key => $"{TypeCode}{Number:D3}";

    public char TypeCode => Type switch
    {
        MessageType.Success => 'S',
        MessageType.Info => 'I',
        MessageType.Warning => 'W',
        MessageType.Error => 'E',
        MessageType.Abort => 'A',
        _ => 'I'
    };
}

/// <summary>
/// Single message catalog (T9): one source of message texts per language.
/// Errors name the field and the fix; every message can carry a help key.
/// </summary>
public static class MessageCatalog
{
    private static readonly Dictionary<(MessageType, int), (string Text, string? HelpKey)> Messages = new()
    {
        [(MessageType.Error, 1)] = ("Field '{0}' is required.", "help.field.required"),
        [(MessageType.Error, 2)] = ("Value '{0}' for field '{1}' is invalid: {2}", "help.field.invalid"),
        [(MessageType.Error, 3)] = ("Document {0} is locked by {1}. Release the lock or open it read-only.", "help.doc.locked"),
        [(MessageType.Error, 4)] = ("Journal is unbalanced: debit {0} <> credit {1}. Correct the lines before posting.", "help.journal.balance"),
        [(MessageType.Error, 5)] = ("Number range {0} is exhausted. Extend the range or contact the administrator.", "help.numrange.exhausted"),
        [(MessageType.Error, 6)] = ("You are not authorized for action {0}. Ask your administrator for permission.", "help.auth.denied"),
        [(MessageType.Success, 1)] = ("Document {0} posted successfully.", null),
        [(MessageType.Success, 2)] = ("Changes to {0} saved.", null),
        [(MessageType.Warning, 1)] = ("No data found for the given selection.", "help.selection.empty"),
        [(MessageType.Warning, 2)] = ("Number range {0} is at {1}% of its maximum.", "help.numrange.warning"),
        [(MessageType.Info, 1)] = ("{0} records processed.", null),
        [(MessageType.Abort, 1)] = ("Processing aborted: {0}", null)
    };

    public static ErpMessage? Resolve(MessageType type, int number, params object?[] args)
    {
        if (!Messages.TryGetValue((type, number), out var entry))
            return null;

        var text = args.Length == 0 ? entry.Text : string.Format(entry.Text, args);
        return new ErpMessage(type, number, text, entry.HelpKey);
    }

    /// <summary>Resolves a message, falling back to a generic message when the number is unknown.</summary>
    public static ErpMessage Get(MessageType type, int number, params object?[] args)
    {
        return Resolve(type, number, args) ??
               new ErpMessage(MessageType.Warning, number, $"Unknown message {type} {number:D3}.", null);
    }

    public static IReadOnlyList<ErpMessage> All =>
        Messages.Select(kv => new ErpMessage(kv.Key.Item1, kv.Key.Item2, kv.Value.Text, kv.Value.HelpKey)).ToList();
}
