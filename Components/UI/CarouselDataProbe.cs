using System.Collections.ObjectModel;

namespace EEE.Components.UI;

public sealed class CarouselDataProbe : ContentView
{
    private readonly ObservableCollection<ProbeItem> _items =
    [
        new("Amoksiklav", "Image from the local public folder", ImageSource.FromFile("amoksiklav.jpg")),
        new("Flyer", "Image from the local public folder", ImageSource.FromFile("flyer.jpg")),
        new("Landing image", "Image from the local public folder", ImageSource.FromFile("landingmobilewhite.png")),
        new("Amoksiklav 2", "Image from the local public folder", ImageSource.FromFile("amoksiklav.jpg")),
        new("Flyer 2", "Image from the local public folder", ImageSource.FromFile("flyer.jpg")),
        new("Landing image 2", "Image from the local public folder", ImageSource.FromFile("landingmobilewhite.png")),
        new("Amoksiklav 3", "Image from the local public folder", ImageSource.FromFile("amoksiklav.jpg"))
    ];

    private readonly AutoPlayCarousel _carousel = new()
    {
        AutoPlay = true,
        AutoPlayIntervalSeconds = 2,
        HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize60", 240),
        SmallColumns = 2,
        MediumColumns = 3,
        LargeColumns = 4,
        ExtraLargeColumns = 4,
        TwoXlColumns = 4,
        ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal)
        {
            ItemSpacing = 12
        }
    };

    public CarouselDataProbe()
    {
        _carousel.ItemTemplate = new DataTemplate(CreateItemView);
        _carousel.ItemsSource = _items;

        var title = new Label
        {
            Text = "Local-data carousel probe",
            FontSize = EEE.Components.UI.TailwindScale.Text("2xl"),
            FontAttributes = FontAttributes.Bold
        };

        Content = new VerticalStackLayout
        {
            Spacing = 16,
            Children = { title, _carousel }
        };
    }

    private View CreateItemView()
    {
        var name = new Label { FontSize = EEE.Components.UI.TailwindScale.Text("lg"), FontAttributes = FontAttributes.Bold };
        name.SetBinding(Label.TextProperty, nameof(ProbeItem.Name));

        var detail = new Label { FontSize = 13 };
        detail.SetBinding(Label.TextProperty, nameof(ProbeItem.Detail));

        var image = new Image
        {
            Aspect = Aspect.AspectFit,
            HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize28", 112)
        };
        image.SetBinding(Image.SourceProperty, nameof(ProbeItem.Image));

        var content = new VerticalStackLayout
        {
            Spacing = 8,
            Children = { image, name, detail }
        };
        var card = new Border
        {
            Padding = 12,
            StrokeThickness = 1,
            Content = content
        };
        card.SetBinding(VisualElement.WidthRequestProperty,
            new Binding(nameof(AutoPlayCarousel.ResponsiveItemWidth)) { Source = _carousel });
        return card;
    }

    private sealed record ProbeItem(string Name, string Detail, ImageSource Image);
}
