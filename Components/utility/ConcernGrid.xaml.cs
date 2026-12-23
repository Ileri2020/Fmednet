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
            new() { Name = "Pain Relief", Category = "Pain Relief", IconSource = "concern_pain.png" },
            new() { Name = "Cough, Cold & Flu", Category = "Cough, Cold & Flu", IconSource = "concern_cold.png" },
            new() { Name = "Mother & Kids", Category = "Baby & Child Health", IconSource = "concern_mother.png" },
            new() { Name = "Gut Health", Category = "Gut Health", IconSource = "concern_gut.png" },
            new() { Name = "Vitamins", Category = "Vitamins", IconSource = "concern_vitamins.png" },
            new() { Name = "His Health", Category = "His Health", IconSource = "concern_men.png" },
            new() { Name = "Her Health", Category = "Her Health", IconSource = "concern_women.png" },
            new() { Name = "Mental Wellness", Category = "Stress & Sleep", IconSource = "concern_wellness.png" }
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
