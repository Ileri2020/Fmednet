using System.Collections.ObjectModel;
using System.Windows.Input;
using EEE.Components.UI;

namespace EEE.Components.Utility;

public partial class ConcernGrid : ContentView
{
    public static readonly BindableProperty CardWidthProperty = BindableProperty.Create(nameof(CardWidth), typeof(double), typeof(ConcernGrid), 180d);

    public ConcernGrid()
    {
        Concerns =
        [
            new() { Name = "Pain Relief", Category = "Pain Relief", IconSource = "concern_pain.png", IconBackground = Color.FromArgb("#FEF2F2"), IconColor = Color.FromArgb("#EF4444") },
            new() { Name = "Cough, Cold & Flu", Category = "Cough, Cold & Flu", IconSource = "concern_cold.png", IconBackground = Color.FromArgb("#EFF6FF"), IconColor = Color.FromArgb("#3B82F6") },
            new() { Name = "Mother & Kids", Category = "Baby & Child Health", IconSource = "concern_mother.png", IconBackground = Color.FromArgb("#FDF2F8"), IconColor = Color.FromArgb("#EC4899") },
            new() { Name = "Gut Health", Category = "Gut Health", IconSource = "concern_gut.png", IconBackground = Color.FromArgb("#FFF7ED"), IconColor = Color.FromArgb("#F97316") },
            new() { Name = "Vitamins", Category = "Vitamins", IconSource = "concern_vitamins.png", IconBackground = Color.FromArgb("#F0FDF4"), IconColor = Color.FromArgb("#22C55E") },
            new() { Name = "His Health", Category = "His Health", IconSource = "concern_men.png", IconBackground = Color.FromArgb("#EEF2FF"), IconColor = Color.FromArgb("#6366F1") },
            new() { Name = "Her Health", Category = "Her Health", IconSource = "concern_women.png", IconBackground = Color.FromArgb("#FAF5FF"), IconColor = Color.FromArgb("#A855F7") },
            new() { Name = "Mental Wellness", Category = "Stress & Sleep", IconSource = "concern_wellness.png", IconBackground = Color.FromArgb("#F0FDFA"), IconColor = Color.FromArgb("#14B8A6") }
        ];
        InitializeComponent();
        SelectCommand = new Command<CommerceConcern>(SelectConcern);
    }

    public double CardWidth { get => (double)GetValue(CardWidthProperty); private set => SetValue(CardWidthProperty, value); }
    public ObservableCollection<CommerceConcern> Concerns { get; }
    public ICommand SelectCommand { get; }
    public event Action<object?, CommerceConcern>? ConcernSelected;

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        if (width <= 0)
            return;

        var columns = width >= TailwindScale.BreakpointLg ? 8 : width >= TailwindScale.BreakpointSm ? 4 : 2;
        var availableWidth = Math.Max(0, width - 32);
        var cardWidth = (availableWidth - columns * 12) / columns;
        if (Math.Abs(CardWidth - cardWidth) > 1)
            CardWidth = cardWidth;
    }

    private void SelectConcern(CommerceConcern? concern)
    {
        if (concern is not null)
            ConcernSelected?.Invoke(this, concern);
    }
}
