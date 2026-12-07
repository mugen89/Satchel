#if DEBUG
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Satchel.Controls;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.Views.Pages;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "Notes: an outline beside long notes" (<c>--debug-v200-only Outline</c>): which paragraphs are headings (the
/// toolbar's H1 and H2, bold ones a little bigger, in a section — not in a list, not too long, not a checklist line); the outline
/// beside a long note with two headings or more when there's room (focus mode), under an Outline button when there isn't (beside
/// the list of notes, a narrow editor), neither for a short note or one with a single heading; a new heading shows up as you type;
/// its ✕ and the ⋯ menu; a jump puts the heading at the top with the caret in it, and the one you're
/// in is marked as you scroll. The look, light and dark.
/// </summary>
internal static partial class DebugAutomation
{
    private static readonly string[] Trip200 =
    [
        "Check the passports are valid for six more months, and that the car insurance covers the ferry crossing.",
        "Leave the spare key with the neighbours, water the plants, and switch the heating to frost mode before leaving.",
        "Print the booking for the cabin and the campsite — the signal near the lake is poor and the office closes at six.",
        "Download the offline maps for the coast road and the mountain pass, and the bus timetable for the old town.",
        "Pack the first-aid kit, sun cream, the warm jackets for the evenings, and the walking boots broken in last month.",
        "Fill the cool box the night before; the first stop for food is two hours in, at the market by the harbour.",
    ];

    /// <summary>A long note: H1 "Before we go", H2 "Packing", H2 "Getting there", H1 "On the way back" — each with several paragraphs.</summary>
    private static (string Content, string Plain) LongNote200(int sections = 4, int paragraphs = 14)
    {
        var doc = new FlowDocument { FontSize = 15 };
        (string Text, int Level)[] heads = [("Before we go", 1), ("Packing", 2), ("Getting there", 2), ("On the way back", 1)];
        foreach (var (text, level) in heads.Take(sections))
        {
            doc.Blocks.Add(new Paragraph(new Run(text)) { FontSize = level == 1 ? 24 : 19, FontWeight = level == 1 ? FontWeights.Bold : FontWeights.SemiBold });
            for (int i = 0; i < paragraphs; i++) doc.Blocks.Add(new Paragraph(new Run(Trip200[i % Trip200.Length])));
        }
        return RichTextEditor.SerializeDocument(doc);
    }

    /// <summary>The note's editor on the Notes page (the visible one).</summary>
    private static async Task<(NotesViewModel Page, RichTextEditor? Rich)> OpenOutlineNote200Async(MainWindow window, MainWindowViewModel vm, string title, (string Content, string Plain) text)
    {
        var store = Svc<DataStore>();
        var note = new Note { Type = NoteType.Text, Title = title, Content = text.Content, PlainText = text.Plain };
        await store.AddAsync(note);
        var page = await PageAsync<NotesViewModel>(vm, "Notes", note.Id, 1200);
        await Until(() => page.Editor?.Note.Id == note.Id, 30);
        RichTextEditor? rich = null;
        await Until(() => (rich = FindVisuals<NoteEditorView>(window).FirstOrDefault(v => v.IsVisible)?.Rich) is { IsVisible: true, ActualWidth: > 0 }, 30);
        return (page, rich);
    }

    /// <summary>Where the headings are (px from the top of the text shown) and which is marked — for a failed check.</summary>
    private static string OutlineState200(RichTextEditor rich, ScrollViewer sv) =>
        $"offset {sv.VerticalOffset:0}/{sv.ScrollableHeight:0}: " + string.Join(", ", rich.OutlineHeadings.Select(h =>
            $"{(h.IsCurrent ? "*" : "")}{h.Text} {h.Paragraph.ContentStart.GetCharacterRect(LogicalDirection.Forward).Top:0}"));

    // ===== which paragraphs are headings =====

    private static Task OutlineRead200Async(StringBuilder log)
    {
        var doc = new FlowDocument { FontSize = 15 };
        void P(string text, double size = 0, bool bold = false, bool semi = false)
        {
            var p = new Paragraph(new Run(text));
            if (size > 0) p.FontSize = size;
            if (bold) p.FontWeight = FontWeights.Bold;
            if (semi) p.FontWeight = FontWeights.SemiBold;
            doc.Blocks.Add(p);
        }
        P("Before we go", 24, bold: true);
        P("Plain text under it.");
        P("Packing", 19, semi: true);
        P("Bold, the text's size", bold: true);
        P("A little bigger and bold", 16.5, bold: true);
        P("A little bigger, not bold", 16.5);
        P(new string('x', 170), 24, bold: true);
        P("   ", 24);
        var mixed = new Paragraph();
        mixed.Inlines.Add(new Run("Big") { FontSize = 24 });
        mixed.Inlines.Add(new Run(" and small"));
        doc.Blocks.Add(mixed);
        var section = new Section();
        section.Blocks.Add(new Paragraph(new Run("In a section")) { FontSize = 24 });
        doc.Blocks.Add(section);
        doc.Blocks.Add(new List(new ListItem(new Paragraph(new Run("In a list")) { FontSize = 24 })));
        P(RichTextEditor.OpenBox + " A checklist line", 24);
        var split = new Paragraph { FontSize = 19 };
        split.Inlines.Add(new Bold(new Run("Getting ")));
        split.Inlines.Add(new Italic(new Run("there")));
        doc.Blocks.Add(split);
        P("  Spaced   out  ", 24);
        var found = RichTextEditor.FindHeadings(doc, 15);
        var said = string.Join(" · ", found.Select(h => $"{h.Level} {h.Text}"));
        Check(log, said == "1 Before we go · 2 Packing · 3 A little bigger and bold · 1 In a section · 2 Getting there · 1 Spaced out",
            $"the headings: {said} (not: bold at the text's size, bigger but not bold, too long, empty, part big, in a list, a checklist line)");
        var many = new FlowDocument { FontSize = 15 };
        for (int i = 0; i < RichTextEditor.OutlineMost + 20; i++) many.Blocks.Add(new Paragraph(new Run($"Part {i + 1}")) { FontSize = 24 });
        Check(log, RichTextEditor.FindHeadings(many, 15).Count == RichTextEditor.OutlineMost, $"at most {RichTextEditor.OutlineMost}");
        return Task.CompletedTask;
    }

    // ===== beside a long note, or under a button =====

    private static async Task OutlineShow200Async(MainWindow window, MainWindowViewModel vm, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        settings.NotesOutline = true;
        await SplitReset200(vm);
        var (page, rich) = await OpenOutlineNote200Async(window, vm, "Summer trip", LongNote200());
        if (rich == null || page.Editor == null)
        {
            Check(log, false, "the note opens in its editor");
            return;
        }
        await Until(() => rich.IsOutlineShown || rich.IsOutlineButtonShown, 30);
        var heads = string.Join(" · ", rich.OutlineHeadings.Select(h => $"{h.Level} {h.Text}"));
        bool roomy = rich.ActualWidth >= RichTextEditor.OutlineMinWidth;
        Check(log, heads == "1 Before we go · 2 Packing · 2 Getting there · 1 On the way back"
                   && (roomy ? rich.IsOutlineShown && !rich.IsOutlineButtonShown : rich.IsOutlineButtonShown && !rich.IsOutlineShown),
            $"a long note with four headings, beside the list of notes ({rich.ActualWidth:0} wide): "
            + (roomy ? "the outline beside it" : "an Outline button — no room beside it") + $" — {heads}");
        if (!roomy)
        {
            rich.OpenOutlinePopup();
            var list = rich.OutlinePopupList;
            await Until(() => rich.IsOutlinePopupOpen && list.IsVisible && FindVisuals<Button>(list).Count(x => x.Tag is OutlineEntry) == 4, 20);
            var go = FindVisuals<Button>(list).Where(x => x.Tag is OutlineEntry).ToList();
            Check(log, rich.IsOutlinePopupOpen && go.Count == 4, $"the Outline button: the headings in a popup ({go.Count})");
            go.ElementAtOrDefault(2)?.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await Until(() => !rich.IsOutlinePopupOpen && rich.OutlineHeadings[2].IsCurrent, 20);
            Check(log, !rich.IsOutlinePopupOpen && rich.OutlineHeadings[2].IsCurrent && rich.Rtb.CaretPosition.Paragraph == rich.OutlineHeadings[2].Paragraph,
                "a click on “Getting there”: there, and the popup closes");
        }

        // focus mode: room beside it
        page.Editor.IsExpanded = true;
        await Until(() => rich.IsOutlineShown, 30);
        Check(log, rich.IsOutlineShown && !rich.IsOutlineButtonShown, $"focus mode ({rich.ActualWidth:0} wide): the outline beside the text, no button");
        var sv = FindVisuals<ScrollViewer>(rich.Rtb).First();
        sv.ScrollToVerticalOffset(0);
        await Until(() => rich.OutlineHeadings[0].IsCurrent, 20);
        Check(log, rich.OutlineHeadings[0].IsCurrent && rich.OutlineHeadings.Count(h => h.IsCurrent) == 1, $"at the top: the first heading is where you are — {OutlineState200(rich, sv)}");

        // a heading typed: it's there a moment later
        var last = rich.Rtb.Document.Blocks.LastBlock as Paragraph;
        rich.Rtb.CaretPosition = last!.ContentStart;
        rich.SetHeading(2);
        await Until(() => rich.OutlineHeadings.Count == 5, 20);
        Check(log, rich.OutlineHeadings.Count == 5 && rich.OutlineHeadings[4] is { Level: 2 } added && added.Text == Trip200[(14 - 1) % Trip200.Length],
            $"a line made a subheading: it's in the outline — {rich.OutlineHeadings.LastOrDefault()?.Text}");
        rich.SetHeading(0);
        await Until(() => rich.OutlineHeadings.Count == 4, 20);
        Check(log, rich.OutlineHeadings.Count == 4, "made normal text again: out of it");

        // ⋯ → Hide / Show the outline, and its ✕
        page.ToggleOutlineCommand.Execute(null);
        await Until(() => !rich.IsOutlineShown, 20);
        Check(log, !rich.IsOutlineShown && !rich.IsOutlineButtonShown && !settings.NotesOutline && rich.OutlineHeadings.Count == 0, "⋯ → Hide the outline: gone, remembered");
        page.ToggleOutlineCommand.Execute(null);
        await Until(() => rich.IsOutlineShown, 20);
        Check(log, rich.IsOutlineShown && settings.NotesOutline, "⋯ → Show the outline: back");
        var hide = FindVisuals<Button>(rich).FirstOrDefault(x => x.IsVisible && (x.ToolTip as string)?.StartsWith("Hide the outline", StringComparison.Ordinal) == true);
        hide?.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        await Until(() => !rich.IsOutlineShown, 20);
        Check(log, hide != null && !rich.IsOutlineShown && !settings.NotesOutline && !page.ShowOutline, "its ✕: hidden, and the setting is off");
        page.ShowOutline = true;
        await Until(() => rich.IsOutlineShown, 20);

        // narrow: no room beside it
        rich.Width = RichTextEditor.OutlineMinWidth - 60;
        await Until(() => !rich.IsOutlineShown, 20);
        Check(log, !rich.IsOutlineShown && rich.IsOutlineButtonShown, $"narrower than {RichTextEditor.OutlineMinWidth:0} (beside another tab): the button instead");
        rich.ClearValue(FrameworkElement.WidthProperty);
        await Until(() => rich.IsOutlineShown, 20);
        Check(log, rich.IsOutlineShown && !rich.IsOutlineButtonShown, "wide again: beside it");
        page.Editor.IsExpanded = false;

        // short, and a single heading
        var (_, shortRich) = await OpenOutlineNote200Async(window, vm, "Short trip", LongNote200(sections: 2, paragraphs: 1));
        await Task.Delay(700);
        Check(log, shortRich is { IsOutlineShown: false, IsOutlineButtonShown: false, OutlineHeadings.Count: 2 },
            $"a short note (two headings, it fits): no outline, no button — {shortRich?.OutlineHeadings.Count} headings");
        var (_, oneRich) = await OpenOutlineNote200Async(window, vm, "One heading", LongNote200(sections: 1, paragraphs: 40));
        await Task.Delay(700);
        Check(log, oneRich is { IsOutlineShown: false, IsOutlineButtonShown: false, OutlineHeadings.Count: 1 }, "a long note with one heading: neither");
    }

    // ===== jumping, and where you are =====

    private static async Task OutlineJump200Async(MainWindow window, MainWindowViewModel vm, StringBuilder log)
    {
        Svc<SettingsService>().Current.NotesOutline = true;
        var (page, rich) = await OpenOutlineNote200Async(window, vm, "Summer trip, jumping", LongNote200());
        if (page.Editor != null) page.Editor.IsExpanded = true;
        if (rich != null) await Until(() => rich.IsOutlineShown, 30);
        if (rich is not { IsOutlineShown: true })
        {
            Check(log, false, "the outline is there (focus mode)");
            return;
        }
        var sv = FindVisuals<ScrollViewer>(rich.Rtb).First();
        var packing = rich.OutlineHeadings[1];
        rich.GoToHeading(packing);
        await Until(() => sv.VerticalOffset > 0 && packing.IsCurrent, 20);
        await Task.Delay(300);
        double top = packing.Paragraph.ContentStart.GetCharacterRect(LogicalDirection.Forward).Top;
        Check(log, sv.VerticalOffset > 0 && top is >= -2 and <= 30 && packing.IsCurrent && rich.OutlineHeadings.Count(h => h.IsCurrent) == 1,
            $"a click on “{packing.Text}”: it's at the top ({top:0} px), marked");
        Check(log, rich.Rtb.CaretPosition.Paragraph == packing.Paragraph && rich.Rtb.IsKeyboardFocusWithin, "the caret is in it, to type on");

        var back = rich.OutlineHeadings[3];
        rich.GoToHeading(back);
        await Until(() => back.IsCurrent, 20);
        await Task.Delay(300);
        Check(log, back.IsCurrent && (Math.Abs(sv.VerticalOffset - sv.ScrollableHeight) < 2 || back.Paragraph.ContentStart.GetCharacterRect(LogicalDirection.Forward).Top < 30),
            "the last one (near the end it can't reach the top): still the one marked");

        sv.ScrollToVerticalOffset(0);
        await Until(() => rich.OutlineHeadings[0].IsCurrent, 20);
        Check(log, rich.OutlineHeadings[0].IsCurrent && !back.IsCurrent, "scrolled back to the top: the first is where you are");
        var getting = rich.OutlineHeadings[2].Paragraph;
        var rect = getting.ContentStart.GetCharacterRect(LogicalDirection.Forward);
        sv.ScrollToVerticalOffset(sv.VerticalOffset + rect.Top + 40);
        await Until(() => rich.OutlineHeadings[2].IsCurrent, 20);
        Check(log, rich.OutlineHeadings[2].IsCurrent, $"scrolled past “Getting there”: it's the one marked — {OutlineState200(rich, sv)}");
        if (page.Editor != null) page.Editor.IsExpanded = false;
    }

    // ===== the look =====

    private static async Task OutlineLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        try
        {
            settings.NotesOutline = true;
            await SplitReset200(vm);
            var (page, rich) = await OpenOutlineNote200Async(window, vm, "Summer trip", LongNote200());
            if (rich != null) await Until(() => rich.IsOutlineShown || rich.IsOutlineButtonShown, 30);
            await Task.Delay(500);
            Capture(window, Path.Combine(dir, "notes-outline-button.png"));
            if (page.Editor != null) page.Editor.IsExpanded = true;
            if (rich != null) await Until(() => rich.IsOutlineShown, 30);
            if (rich is not { IsOutlineShown: true })
            {
                Check(log, false, "the outline is there (focus mode)");
                return;
            }
            rich.GoToHeading(rich.OutlineHeadings[1]);
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "notes-outline.png"));
            var texts = FindVisuals<TextBlock>(rich).Where(t => t.IsVisible).Select(t => t.Text).ToList();
            string[] wanted = ["Outline", "Before we go", "Packing", "Getting there", "On the way back"];
            var missing = wanted.Where(w => !texts.Contains(w)).ToList();
            Check(log, missing.Count == 0, "the outline: " + (missing.Count == 0 ? string.Join(" · ", wanted) : "missing " + string.Join(", ", missing)));
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "notes-outline-dark.png"));
            if (page.Editor != null) page.Editor.IsExpanded = false;
        }
        finally
        {
            settings.Theme = theme;
        }
    }
}
#endif
