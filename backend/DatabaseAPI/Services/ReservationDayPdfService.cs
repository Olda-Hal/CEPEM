using PdfSharpCore;
using PdfSharpCore.Drawing;
using PdfSharpCore.Fonts;
using PdfSharpCore.Pdf;

namespace DatabaseAPI.Services;

public sealed record ReservationDayPdfRow(
    string Time,
    string Patient,
    string Contact,
    string Examination,
    string Doctor,
    bool Confirmed,
    string Note);

public interface IReservationDayPdfService
{
    byte[] Render(
        string hospitalName,
        DateOnly date,
        IReadOnlyList<ReservationDayPdfRow> rows,
        string? language);
}

/// <summary>
/// Renders the staff's day list ("who is coming, when and for what") as an
/// A4 landscape PDF. Uses the DejaVu fonts shipped with the Linux runtime so
/// Czech diacritics render correctly.
/// </summary>
public class ReservationDayPdfService : IReservationDayPdfService
{
    private const double Margin = 32;
    private const double HeaderHeight = 24;
    private const double RowHeight = 20;

    private static readonly double[] ColumnWeights = { 0.08, 0.15, 0.20, 0.17, 0.15, 0.11, 0.14 };

    static ReservationDayPdfService()
    {
        if (GlobalFontSettings.FontResolver == null)
        {
            GlobalFontSettings.FontResolver = new DejaVuFontResolver();
        }
    }

    public byte[] Render(
        string hospitalName,
        DateOnly date,
        IReadOnlyList<ReservationDayPdfRow> rows,
        string? language)
    {
        var labels = Labels.For(language);

        var document = new PdfDocument();
        document.Info.Title = $"{labels.Title} {date:dd.MM.yyyy}";

        var page = AddPage(document);
        var gfx = XGraphics.FromPdfPage(page);
        var y = DrawTitle(gfx, page, labels, hospitalName, date);

        if (rows.Count == 0)
        {
            gfx.DrawString(
                labels.Empty,
                new XFont(DejaVuFontResolver.FamilyName, 11, XFontStyle.Regular),
                new XSolidBrush(XColor.FromArgb(110, 110, 110)),
                new XRect(Margin, y + 10, page.Width.Point - 2 * Margin, 24),
                XStringFormats.Center);
        }
        else
        {
            y = DrawTableHeader(gfx, page, labels, y);

            var bodyFont = new XFont(DejaVuFontResolver.FamilyName, 9, XFontStyle.Regular);
            var rowBackground = new XSolidBrush(XColor.FromArgb(246, 247, 249));
            var linePen = new XPen(XColor.FromArgb(220, 223, 228), 0.6);

            for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
            {
                var row = rows[rowIndex];

                if (y + RowHeight > page.Height.Point - 44)
                {
                    gfx.Dispose();
                    page = AddPage(document);
                    gfx = XGraphics.FromPdfPage(page);
                    y = DrawTitle(gfx, page, labels, hospitalName, date, repeat: true);
                    y = DrawTableHeader(gfx, page, labels, y);
                }

                var usableWidth = page.Width.Point - 2 * Margin;
                var x = Margin;

                if (rowIndex % 2 == 1)
                {
                    gfx.DrawRectangle(rowBackground, x, y, usableWidth, RowHeight);
                }

                DrawCell(gfx, row.Time, bodyFont, ref x, y, usableWidth * ColumnWeights[0], XStringFormats.Center);
                DrawCell(gfx, row.Patient, bodyFont, ref x, y, usableWidth * ColumnWeights[1]);
                DrawCell(gfx, row.Contact, bodyFont, ref x, y, usableWidth * ColumnWeights[2]);
                DrawCell(gfx, row.Examination, bodyFont, ref x, y, usableWidth * ColumnWeights[3]);
                DrawCell(gfx, row.Doctor, bodyFont, ref x, y, usableWidth * ColumnWeights[4]);
                DrawCell(
                    gfx,
                    row.Confirmed ? labels.Confirmed : labels.Pending,
                    bodyFont,
                    ref x,
                    y,
                    usableWidth * ColumnWeights[5],
                    XStringFormats.Center);
                DrawCell(gfx, row.Note, bodyFont, ref x, y, usableWidth * ColumnWeights[6]);

                gfx.DrawLine(linePen, Margin, y + RowHeight, Margin + usableWidth, y + RowHeight);
                y += RowHeight;
            }
        }

        gfx.Dispose();

        DrawFooters(document, labels);
        using var stream = new MemoryStream();
        document.Save(stream, false);
        return stream.ToArray();
    }

    private static PdfPage AddPage(PdfDocument document)
    {
        var page = document.AddPage();
        page.Orientation = PageOrientation.Landscape;
        return page;
    }

    private static double DrawTitle(
        XGraphics gfx,
        PdfPage page,
        Labels labels,
        string hospitalName,
        DateOnly date,
        bool repeat = false)
    {
        var titleFont = new XFont(
            DejaVuFontResolver.FamilyName,
            repeat ? 11 : 15,
            XFontStyle.Bold);
        var subtitleFont = new XFont(DejaVuFontResolver.FamilyName, 9, XFontStyle.Regular);

        gfx.DrawString(
            $"{labels.Title} – {hospitalName}",
            titleFont,
            XBrushes.Black,
            new XRect(Margin, Margin, page.Width.Point - 2 * Margin, 20),
            XStringFormats.CenterLeft);

        var subtitleY = Margin + (repeat ? 16 : 22);
        gfx.DrawString(
            $"{date:dd.MM.yyyy} · {labels.Generated} {DateTime.Now:dd.MM.yyyy HH:mm}",
            subtitleFont,
            new XSolidBrush(XColor.FromArgb(110, 110, 110)),
            new XRect(Margin, subtitleY, page.Width.Point - 2 * Margin, 14),
            XStringFormats.CenterLeft);

        return subtitleY + 18;
    }

    private static double DrawTableHeader(
        XGraphics gfx,
        PdfPage page,
        Labels labels,
        double y)
    {
        var font = new XFont(DejaVuFontResolver.FamilyName, 9, XFontStyle.Bold);
        var usableWidth = page.Width.Point - 2 * Margin;
        var x = Margin;

        gfx.DrawRectangle(
            new XSolidBrush(XColor.FromArgb(232, 238, 245)),
            x,
            y,
            usableWidth,
            HeaderHeight);

        var headers = new[]
        {
            labels.Time, labels.Patient, labels.Contact,
            labels.Examination, labels.Doctor, labels.Status, labels.Note
        };

        for (var index = 0; index < headers.Length; index++)
        {
            var width = usableWidth * ColumnWeights[index];
            gfx.DrawString(
                headers[index],
                font,
                XBrushes.Black,
                new XRect(x + 3, y, width - 6, HeaderHeight),
                index is 0 or 5 ? XStringFormats.Center : XStringFormats.CenterLeft);
            x += width;
        }

        gfx.DrawLine(
            new XPen(XColor.FromArgb(180, 188, 198), 0.8),
            Margin,
            y + HeaderHeight,
            Margin + usableWidth,
            y + HeaderHeight);

        return y + HeaderHeight;
    }

    private static void DrawCell(
        XGraphics gfx,
        string text,
        XFont font,
        ref double x,
        double y,
        double width,
        XStringFormat? format = null)
    {
        var fitted = Fit(text, width, font.Size);
        gfx.DrawString(
            fitted,
            font,
            XBrushes.Black,
            new XRect(x + 3, y, width - 6, RowHeight),
            format ?? XStringFormats.CenterLeft);
        x += width;
    }

    private static string Fit(string? text, double width, double fontSize)
    {
        var value = text ?? string.Empty;
        var maxChars = Math.Max(3, (int)(width / (fontSize * 0.56)));
        return value.Length <= maxChars ? value : value[..(maxChars - 1)] + "…";
    }

    private static void DrawFooters(PdfDocument document, Labels labels)
    {
        var font = new XFont(DejaVuFontResolver.FamilyName, 8, XFontStyle.Regular);
        for (var index = 0; index < document.PageCount; index++)
        {
            using var gfx = XGraphics.FromPdfPage(document.Pages[index], XGraphicsPdfPageOptions.Append);
            var page = document.Pages[index];
            gfx.DrawString(
                $"{labels.Page} {index + 1} / {document.PageCount}",
                font,
                new XSolidBrush(XColor.FromArgb(110, 110, 110)),
                new XRect(Margin, page.Height.Point - 28, page.Width.Point - 2 * Margin, 16),
                XStringFormats.CenterRight);
        }
    }

    private sealed record Labels(
        string Title,
        string Generated,
        string Time,
        string Patient,
        string Contact,
        string Examination,
        string Doctor,
        string Status,
        string Note,
        string Confirmed,
        string Pending,
        string Empty,
        string Page)
    {
        public static Labels For(string? language) =>
            (language ?? "cs").Trim().ToLowerInvariant() switch
            {
                "en" => new Labels(
                    "Reservations", "Generated", "Time", "Patient", "Contact",
                    "Examination", "Doctor", "Status", "Note",
                    "CONFIRMED", "WAITING", "No reservations for this day.", "Page"),
                "nl" => new Labels(
                    "Reserveringen", "Gegenereerd", "Tijd", "Patiënt", "Contact",
                    "Onderzoek", "Arts", "Status", "Notitie",
                    "BEVESTIGD", "WACHT", "Geen reserveringen voor deze dag.", "Pagina"),
                _ => new Labels(
                    "Rezervace", "Vygenerováno", "Čas", "Pacient", "Kontakt",
                    "Vyšetření", "Lékař", "Stav", "Poznámka",
                    "POTVRZENO", "ČEKÁ", "Pro tento den nejsou žádné rezervace.", "Strana")
            };
    }
}

/// <summary>
/// Supplies DejaVu Sans (regular + bold) from the Linux runtime to PDFsharp.
/// </summary>
internal sealed class DejaVuFontResolver : IFontResolver
{
    public const string FamilyName = "DejaVu Sans";

    private const string RegularFace = "DejaVuSans#";
    private const string BoldFace = "DejaVuSans-Bold#";

    private static readonly string[] RegularCandidates =
    {
        "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
        "/usr/share/fonts/dejavu/DejaVuSans.ttf",
        "/usr/share/fonts/TTF/DejaVuSans.ttf",
        @"C:\Windows\Fonts\arial.ttf"
    };

    private static readonly string[] BoldCandidates =
    {
        "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
        "/usr/share/fonts/dejavu/DejaVuSans-Bold.ttf",
        "/usr/share/fonts/TTF/DejaVuSans-Bold.ttf",
        @"C:\Windows\Fonts\arialbd.ttf"
    };

    private readonly Dictionary<string, byte[]> _cache = new(StringComparer.Ordinal);

    public string DefaultFontName => FamilyName;

    public FontResolverInfo ResolveTypeface(string familyName, bool isBold, bool isItalic) =>
        new(isBold ? BoldFace : RegularFace);

    public byte[] GetFont(string faceName)
    {
        lock (_cache)
        {
            if (_cache.TryGetValue(faceName, out var cached))
            {
                return cached;
            }

            var path = faceName == BoldFace
                ? FindFont(BoldCandidates)
                : FindFont(RegularCandidates);

            var bytes = File.ReadAllBytes(path);
            _cache[faceName] = bytes;
            return bytes;
        }
    }

    private static string FindFont(string[] candidates)
    {
        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException(
            "No DejaVu/Arial font found for PDF generation. Install ttf-dejavu in the runtime image.");
    }
}
