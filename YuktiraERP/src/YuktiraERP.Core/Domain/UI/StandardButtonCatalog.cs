namespace YuktiraERP.Core.Domain.UI;

/// <summary>Page type declared by every T-code (T1).</summary>
public enum TCodePageType
{
    CreateChange,
    Display,
    MasterData,
    SelectionList,
    ResultList,
    Overview,
    Run,
    Configuration,
    Worklist,
    Kiosk
}

public enum ButtonLocation
{
    StandardToolbar,
    ApplicationToolbar,
    Menu,
    Overflow
}

public sealed record StandardButton(
    string Code,
    string Name,
    string Icon,
    string Shortcut,
    ButtonLocation Location,
    IReadOnlyList<TCodePageType> PageTypes,
    string EnabledWhen,
    string PermissionCode,
    bool IsProtected);

public sealed record ButtonConformanceRow(TCodePageType PageType, string ButtonCode, string Status);

/// <summary>
/// Standard button catalog (S1): one definition per button, one shared
/// implementation per behavior (S4). Pages declare which buttons they render;
/// the conformance report (S7) compares against the catalog.
/// </summary>
public static class StandardButtonCatalog
{
    private static StandardButton Btn(string code, string name, string icon, string shortcut,
        ButtonLocation location, string[] pageTypes, string enabledWhen, string permission,
        bool isProtected = false) =>
        new(code, name, icon, shortcut, location,
            pageTypes.Select(Enum.Parse<TCodePageType>).ToList(),
            enabledWhen, permission, isProtected);

    private static readonly string[] AllPageTypes = Enum.GetNames<TCodePageType>();

    /// <summary>Standard toolbar shown on every page, in fixed order (S2).</summary>
    public static IReadOnlyList<StandardButton> StandardToolbar { get; } = new List<StandardButton>
    {
        Btn("ENTER", "Enter", "bi-arrow-return-left", "Enter", ButtonLocation.StandardToolbar, AllPageTypes,
            "always", "ui.enter"),
        Btn("SAVE", "Save", "bi-check2", "Ctrl+S", ButtonLocation.StandardToolbar, AllPageTypes,
            "document is dirty and editable", "ui.save"),
        Btn("BACK", "Back", "bi-arrow-left", "F3", ButtonLocation.StandardToolbar, AllPageTypes,
            "always", "ui.back"),
        Btn("EXIT", "Exit", "bi-box-arrow-right", "Shift+F3", ButtonLocation.StandardToolbar, AllPageTypes,
            "always", "ui.exit"),
        Btn("CANCEL", "Cancel", "bi-x-circle", "F12", ButtonLocation.StandardToolbar, AllPageTypes,
            "document is editable", "ui.cancel"),
        Btn("PRINT", "Print", "bi-printer", "Ctrl+P", ButtonLocation.StandardToolbar, AllPageTypes,
            "document saved", "ui.print", isProtected: true),
        Btn("FIND", "Find", "bi-search", "Ctrl+F", ButtonLocation.StandardToolbar, AllPageTypes,
            "always", "ui.find"),
        Btn("HELP", "Help", "bi-question-circle", "F1", ButtonLocation.StandardToolbar, AllPageTypes,
            "always", "ui.help"),
        Btn("VALUE_HELP", "Value help", "bi-list", "F4", ButtonLocation.StandardToolbar, AllPageTypes,
            "field is focused", "ui.value_help")
    };

    /// <summary>Application toolbar buttons per page type (S3).</summary>
    public static IReadOnlyList<StandardButton> ApplicationToolbar { get; } = new List<StandardButton>
    {
        // CreateChange
        Btn("POST", "Post", "bi-check2-all", "Ctrl+Enter", ButtonLocation.ApplicationToolbar, ["CreateChange"],
            "document is valid", "doc.post", isProtected: true),
        Btn("CHECK", "Check", "bi-clipboard-check", "Ctrl+F2", ButtonLocation.ApplicationToolbar, ["CreateChange"],
            "always", "doc.check"),
        Btn("HOLD", "Hold", "bi-pause-circle", "Ctrl+H", ButtonLocation.ApplicationToolbar, ["CreateChange", "MasterData"],
            "document is draft", "doc.hold"),
        Btn("DISPLAY_CHANGE", "Display/Change", "bi-arrow-repeat", "Ctrl+E", ButtonLocation.ApplicationToolbar,
            ["CreateChange", "Display", "MasterData"], "always", "doc.display_change"),
        Btn("DOCUMENT_FLOW", "Document flow", "bi-diagram-3", "Ctrl+Shift+F", ButtonLocation.ApplicationToolbar,
            ["CreateChange", "Display", "MasterData", "Worklist"], "document saved", "doc.document_flow", isProtected: true),
        Btn("SIMULATE", "Simulate", "bi-play", "Ctrl+F9", ButtonLocation.ApplicationToolbar, ["CreateChange", "Run"],
            "document is valid", "doc.simulate"),
        Btn("COPY_FROM", "Copy from", "bi-files", "", ButtonLocation.ApplicationToolbar, ["CreateChange"],
            "always", "doc.copy_from"),
        Btn("ATTACHMENTS", "Attachments", "bi-paperclip", "", ButtonLocation.ApplicationToolbar,
            ["CreateChange", "Display", "MasterData"], "document saved", "doc.attachments"),
        Btn("NOTES", "Notes", "bi-sticky", "", ButtonLocation.ApplicationToolbar,
            ["CreateChange", "Display", "MasterData"], "always", "doc.notes"),
        Btn("OUTPUT_PREVIEW", "Output preview", "bi-envelope-paper", "", ButtonLocation.ApplicationToolbar,
            ["CreateChange"], "document saved", "doc.output_preview"),
        Btn("WORKFLOW_STATUS", "Workflow status", "bi-diagram-2", "", ButtonLocation.ApplicationToolbar,
            ["CreateChange", "Display"], "always", "doc.workflow_status"),

        // Display
        Btn("CHANGE_HISTORY", "Change history", "bi-clock-history", "", ButtonLocation.ApplicationToolbar,
            ["Display", "MasterData"], "document saved", "doc.change_history", isProtected: true),

        // MasterData
        Btn("WHERE_USED", "Where-used", "bi-search-heart", "", ButtonLocation.ApplicationToolbar, ["MasterData"],
            "record saved", "md.where_used"),
        Btn("COPY", "Copy", "bi-copy", "", ButtonLocation.ApplicationToolbar, ["MasterData"],
            "record saved", "md.copy"),
        Btn("MARK_DELETION", "Mark for deletion", "bi-trash", "", ButtonLocation.ApplicationToolbar, ["MasterData"],
            "record saved", "md.mark_deletion"),
        Btn("BLOCK", "Block", "bi-lock", "", ButtonLocation.ApplicationToolbar, ["MasterData"],
            "record is active", "md.block"),

        // SelectionList
        Btn("EXECUTE", "Execute", "bi-play-fill", "F8", ButtonLocation.ApplicationToolbar,
            ["SelectionList", "Run"], "selection is valid", "run.execute"),
        Btn("VARIANT_GET", "Get variant", "bi-bookmark", "", ButtonLocation.ApplicationToolbar, ["SelectionList"],
            "always", "run.variant_get"),
        Btn("VARIANT_SAVE", "Save variant", "bi-bookmark-plus", "", ButtonLocation.ApplicationToolbar, ["SelectionList"],
            "selection is valid", "run.variant_save"),
        Btn("BACKGROUND_RUN", "Background run", "bi-clock", "", ButtonLocation.ApplicationToolbar, ["SelectionList", "Run"],
            "selection is valid", "run.background"),
        Btn("CLEAR", "Clear", "bi-eraser", "", ButtonLocation.ApplicationToolbar, ["SelectionList"],
            "always", "run.clear"),

        // ResultList
        Btn("SORT", "Sort", "bi-sort-down", "", ButtonLocation.ApplicationToolbar, ["ResultList"],
            "results loaded", "grid.sort"),
        Btn("FILTER", "Filter", "bi-funnel", "", ButtonLocation.ApplicationToolbar, ["ResultList"],
            "results loaded", "grid.filter"),
        Btn("TOTALS", "Totals", "bi-calculator", "", ButtonLocation.ApplicationToolbar, ["ResultList"],
            "results loaded", "grid.totals"),
        Btn("LAYOUT", "Layout", "bi-layout-three-columns", "", ButtonLocation.ApplicationToolbar, ["ResultList"],
            "results loaded", "grid.layout"),
        Btn("COLUMN_CHOOSER", "Columns", "bi-columns", "", ButtonLocation.ApplicationToolbar, ["ResultList"],
            "results loaded", "grid.columns"),
        Btn("EXPORT_EXCEL", "Export", "bi-file-earmark-excel", "", ButtonLocation.ApplicationToolbar, ["ResultList"],
            "results loaded", "grid.export"),
        Btn("DETAILS", "Details", "bi-eye", "", ButtonLocation.ApplicationToolbar, ["ResultList"],
            "row selected", "grid.details"),
        Btn("REFRESH", "Refresh", "bi-arrow-clockwise", "F5", ButtonLocation.ApplicationToolbar,
            ["ResultList", "Overview"], "always", "grid.refresh"),

        // Worklist
        Btn("OPEN", "Open", "bi-box-arrow-up-right", "", ButtonLocation.ApplicationToolbar, ["Worklist"],
            "row selected", "worklist.open"),
        Btn("APPROVE", "Approve", "bi-check2-circle", "", ButtonLocation.ApplicationToolbar, ["Worklist"],
            "maker-checker satisfied", "worklist.approve", isProtected: true),
        Btn("REJECT", "Reject", "bi-x-octagon", "", ButtonLocation.ApplicationToolbar, ["Worklist"],
            "maker-checker satisfied", "worklist.reject", isProtected: true),
        Btn("FORWARD", "Forward", "bi-share", "", ButtonLocation.ApplicationToolbar, ["Worklist"],
            "row selected", "worklist.forward"),

        // Kiosk
        Btn("SCAN", "Scan", "bi-upc-scan", "Ctrl+1", ButtonLocation.ApplicationToolbar, ["Kiosk"],
            "scanner ready", "kiosk.scan"),
        Btn("CONFIRM", "Confirm", "bi-check-lg", "Ctrl+2", ButtonLocation.ApplicationToolbar, ["Kiosk"],
            "scan captured", "kiosk.confirm"),

        // Configuration
        Btn("ADD_ROW", "Add row", "bi-plus", "", ButtonLocation.ApplicationToolbar, ["Configuration"],
            "always", "config.add"),
        Btn("DELETE_ROW", "Delete row", "bi-dash", "", ButtonLocation.ApplicationToolbar, ["Configuration"],
            "row selected", "config.delete"),
        Btn("COPY_ROW", "Copy row", "bi-copy", "", ButtonLocation.ApplicationToolbar, ["Configuration"],
            "row selected", "config.copy"),
        Btn("CHANGE_LOG", "Change log", "bi-clock-history", "", ButtonLocation.ApplicationToolbar, ["Configuration"],
            "always", "config.change_log")
    };

    public static IReadOnlyList<StandardButton> All =>
        StandardToolbar.Concat(ApplicationToolbar).ToList();

    public static IReadOnlyList<StandardButton> ForPageType(TCodePageType pageType) =>
        ApplicationToolbar.Where(b => b.PageTypes.Contains(pageType)).ToList();

    /// <summary>Exactly one primary action per page type (T4); never a destructive one.</summary>
    public static string PrimaryAction(TCodePageType pageType) => pageType switch
    {
        TCodePageType.CreateChange => "POST",
        TCodePageType.Display => "DISPLAY_CHANGE",
        TCodePageType.MasterData => "SAVE",
        TCodePageType.SelectionList => "EXECUTE",
        TCodePageType.ResultList => "DETAILS",
        TCodePageType.Overview => "REFRESH",
        TCodePageType.Run => "EXECUTE",
        TCodePageType.Configuration => "SAVE",
        TCodePageType.Worklist => "OPEN",
        TCodePageType.Kiosk => "SCAN",
        _ => "SAVE"
    };

    /// <summary>Conformance report (S7): every required button Present or Missing.</summary>
    public static IReadOnlyList<ButtonConformanceRow> Conform(TCodePageType pageType, IEnumerable<string> presentCodes)
    {
        var present = new HashSet<string>(presentCodes, StringComparer.OrdinalIgnoreCase);
        var rows = new List<ButtonConformanceRow>();

        foreach (var button in StandardToolbar)
            rows.Add(new ButtonConformanceRow(pageType, button.Code, present.Contains(button.Code) ? "Present" : "Missing"));

        foreach (var button in ForPageType(pageType))
            rows.Add(new ButtonConformanceRow(pageType, button.Code, present.Contains(button.Code) ? "Present" : "Missing"));

        return rows;
    }

    /// <summary>Protected buttons can never be dropped, only restricted by role (S6).</summary>
    public static bool IsProtected(string buttonCode) =>
        All.Any(b => string.Equals(b.Code, buttonCode, StringComparison.OrdinalIgnoreCase) && b.IsProtected);
}
