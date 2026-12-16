using MudBlazor;
using Sergin.SharedKernel.Presentation.Blazor.Theming;

namespace Sergin.MeterMinder.Hosts.All.Theming;

/// <summary>
/// The Meter Minder design system as a MudBlazor theme: the Petrol palette in light and dark, IBM Plex type on the
/// MudBlazor <c>Typo</c> scale, and the layout sizes. The values are the design system's tokens; change them there
/// first.
/// </summary>
internal static class MeterMinderTheme
{
    /// <summary>
    /// Bump when a value below changes, so browsers drop a theme they stored under the old one.
    /// </summary>
    public const string Version = "meter-minder-2026-12";

    private static readonly string[] Sans = ["IBM Plex Sans", "Segoe UI", "system-ui", "sans-serif"];

    /// <summary>
    /// Points the shell at this theme.
    /// </summary>
    public static void Configure(SerginThemeOptions options)
    {
        options.CreateTheme = Create;
        options.Version = Version;
        options.AppBarElevation = 0;
        options.DrawerElevation = 0;
        options.FontFamily = "IBM Plex Sans";
        options.DefaultBorderRadius = 6;
    }

    /// <summary>
    /// Creates a new theme instance.
    /// </summary>
    public static MudTheme Create() => new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = "#0d5c63",
            PrimaryContrastText = "#ffffff",
            Secondary = "#3e4c5e",
            SecondaryContrastText = "#ffffff",
            Tertiary = "#b87700",
            TertiaryContrastText = "#1f1600",
            Info = "#1a639f",
            Success = "#17714a",
            Warning = "#9a5b00",
            Error = "#b42318",
            Background = "#f3f5f7",
            BackgroundGray = "#eef2f5",
            Surface = "#ffffff",
            AppbarBackground = "#ffffff",
            AppbarText = "#15212c",
            DrawerBackground = "#0e1b26",
            DrawerText = "#c9d4de",
            DrawerIcon = "#8394a5",
            TextPrimary = "#15212c",
            TextSecondary = "#526170",
            TextDisabled = "#93a0ac",
            ActionDefault = "#526170",
            LinesDefault = "#dce2e8",
            LinesInputs = "#7d8b99",
            Divider = "#dce2e8",
            TableLines = "#e6ebf0",
            TableHover = "#f5f8fa",
            TableStriped = "#f8fafb",
        },
        PaletteDark = new PaletteDark
        {
            Primary = "#5cc8cc",
            PrimaryContrastText = "#04282b",
            Secondary = "#a9b7c6",
            SecondaryContrastText = "#0b141c",
            Tertiary = "#f2b935",
            TertiaryContrastText = "#1f1600",
            Info = "#6bb0ea",
            Success = "#4cc28a",
            Warning = "#f0b04a",
            Error = "#f2766b",
            Background = "#0a121a",
            BackgroundGray = "#0d1720",
            Surface = "#101b25",
            AppbarBackground = "#101b25",
            AppbarText = "#e5ecf2",
            DrawerBackground = "#08111a",
            DrawerText = "#c9d4de",
            DrawerIcon = "#7a8a9a",
            TextPrimary = "#e5ecf2",
            TextSecondary = "#9caebf",
            TextDisabled = "#56677a",
            ActionDefault = "#9caebf",
            LinesDefault = "#22313f",
            LinesInputs = "#5b6d7f",
            Divider = "#22313f",
            TableLines = "#1c2a37",
            TableHover = "#142230",
            TableStriped = "#16232f",
        },
        Typography = new Typography
        {
            Default = new DefaultTypography { FontFamily = Sans, FontSize = "14px", LineHeight = "22px", FontWeight = "400", LetterSpacing = "normal" },
            H1 = new H1Typography { FontFamily = Sans, FontSize = "32px", LineHeight = "40px", FontWeight = "600", LetterSpacing = "-0.01em" },
            H2 = new H2Typography { FontFamily = Sans, FontSize = "26px", LineHeight = "34px", FontWeight = "600", LetterSpacing = "-0.01em" },
            H3 = new H3Typography { FontFamily = Sans, FontSize = "22px", LineHeight = "30px", FontWeight = "600", LetterSpacing = "normal" },
            H4 = new H4Typography { FontFamily = Sans, FontSize = "20px", LineHeight = "28px", FontWeight = "600", LetterSpacing = "normal" },
            H5 = new H5Typography { FontFamily = Sans, FontSize = "17px", LineHeight = "24px", FontWeight = "600", LetterSpacing = "normal" },
            H6 = new H6Typography { FontFamily = Sans, FontSize = "15px", LineHeight = "22px", FontWeight = "600", LetterSpacing = "normal" },
            Subtitle1 = new Subtitle1Typography { FontFamily = Sans, FontSize = "15px", LineHeight = "22px", FontWeight = "500", LetterSpacing = "normal" },
            Subtitle2 = new Subtitle2Typography { FontFamily = Sans, FontSize = "13px", LineHeight = "20px", FontWeight = "600", LetterSpacing = "normal" },
            Body1 = new Body1Typography { FontFamily = Sans, FontSize = "14px", LineHeight = "22px", FontWeight = "400", LetterSpacing = "normal" },
            Body2 = new Body2Typography { FontFamily = Sans, FontSize = "13px", LineHeight = "20px", FontWeight = "400", LetterSpacing = "normal" },
            Button = new ButtonTypography { FontFamily = Sans, FontSize = "13px", LineHeight = "20px", FontWeight = "600", LetterSpacing = "0.01em", TextTransform = "none" },
            Caption = new CaptionTypography { FontFamily = Sans, FontSize = "12px", LineHeight = "16px", FontWeight = "400", LetterSpacing = "normal" },
            Overline = new OverlineTypography { FontFamily = Sans, FontSize = "11px", LineHeight = "16px", FontWeight = "600", LetterSpacing = "0.08em", TextTransform = "uppercase" },
        },
        LayoutProperties = new LayoutProperties
        {
            DefaultBorderRadius = "6px",
            AppbarHeight = "56px",
            DrawerWidthLeft = "264px",
            DrawerWidthRight = "264px",
            DrawerMiniWidthLeft = "64px",
            DrawerMiniWidthRight = "64px",
        },
    };
}
