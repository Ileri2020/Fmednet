namespace EEE.Components.UI;

public class AspectRatio : ContentView
{
    public static readonly BindableProperty RatioProperty=BindableProperty.Create(nameof(Ratio),typeof(double),typeof(AspectRatio),1d,propertyChanged:(b,o,n)=>((AspectRatio)b).UpdateSize());
    public AspectRatio(){SizeChanged+=(_,_)=>UpdateSize();}
    public double Ratio {get=>(double)GetValue(RatioProperty);set=>SetValue(RatioProperty,value);}
    private void UpdateSize(){if(Width>0&&Ratio>0)HeightRequest=Width/Ratio;}
}
public enum ChartKind { Bar, Line }
public class Chart : ContentView
{
    public static readonly BindableProperty ValuesProperty=BindableProperty.Create(nameof(Values),typeof(IList<double>),typeof(Chart),defaultValueCreator:_=>new List<double>(),propertyChanged:(b,o,n)=>((Chart)b).Refresh());
    public static readonly BindableProperty KindProperty=BindableProperty.Create(nameof(Kind),typeof(ChartKind),typeof(Chart),ChartKind.Bar,propertyChanged:(b,o,n)=>((Chart)b).Refresh());
    public static readonly BindableProperty SeriesColorProperty=BindableProperty.Create(nameof(SeriesColor),typeof(Color),typeof(Chart),defaultValueCreator:_=>TailwindScale.ThemeColor("ThemePrimaryLight","ThemePrimaryDark",Colors.Transparent),propertyChanged:(b,o,n)=>((Chart)b).Refresh());
    private readonly Surface _surface=new();
    public Chart()
    {
        Content = _surface;
        _surface.Owner = this;
        this.Themed("SeriesColor", "ThemePrimary");
    }
    public IList<double> Values {get=>(IList<double>)GetValue(ValuesProperty);set=>SetValue(ValuesProperty,value);}
    public ChartKind Kind {get=>(ChartKind)GetValue(KindProperty);set=>SetValue(KindProperty,value);}
    public Color SeriesColor {get=>(Color)GetValue(SeriesColorProperty);set=>SetValue(SeriesColorProperty,value);}
    private void Refresh()=>_surface.Invalidate();
    private sealed class Surface : GraphicsView, IDrawable
    {
        public Chart? Owner {get;set;}
        public Surface(){Drawable=this;}
        public void Draw(ICanvas c,RectF r){var chart=Owner;if(chart is null||chart.Values.Count==0)return;var v=chart.Values;var max=Math.Max(1,v.Max());float l=30,t=8,w=Math.Max(1,r.Width-36),h=Math.Max(1,r.Height-20);c.StrokeSize=1;c.StrokeColor=TailwindScale.ThemeColor("ThemeBorderLight","ThemeBorderDark",Colors.Transparent);for(int row=0;row<=4;row++){float y=t+h*row/4f;c.DrawLine(l,y,l+w,y);if(row<4)c.DrawString(((int)(max*(4-row)/4)).ToString(),0,y-7,l-4,14,HorizontalAlignment.Right,VerticalAlignment.Center);}
            if(chart.Kind==ChartKind.Bar){c.FillColor=chart.SeriesColor;float slot=w/v.Count;for(int i=0;i<v.Count;i++){float bh=(float)(h*v[i]/max);c.FillRoundedRectangle(l+i*slot+slot*.18f,t+h-bh,slot*.64f,bh,3);}return;}
            var points=new PointF[v.Count];for(int i=0;i<v.Count;i++)points[i]=new PointF(l+i*w/Math.Max(1,v.Count-1),t+h-(float)(h*v[i]/max));
            var area=new PathF();area.MoveTo(points[0].X,t+h);area.LineTo(points[0].X,points[0].Y);for(int i=1;i<points.Length;i++)area.LineTo(points[i].X,points[i].Y);area.LineTo(points[^1].X,t+h);area.Close();c.FillColor=chart.SeriesColor.WithAlpha(.16f);c.FillPath(area);
            c.StrokeColor=chart.SeriesColor;c.StrokeSize=2.5f;var line=new PathF();line.MoveTo(points[0]);for(int i=1;i<points.Length;i++)line.LineTo(points[i]);c.DrawPath(line);}
    }
}
public class ChartContainer : ContentView { }
public class ChartTooltip : ContentView { }
public class Calendar : ContentView
{
    public static readonly BindableProperty SelectedDateProperty=BindableProperty.Create(nameof(SelectedDate),typeof(DateTime?),typeof(Calendar),null,BindingMode.TwoWay);
    public Calendar(){InputSizing.Apply(this);var picker=new DatePicker();picker.SetBinding(DatePicker.DateProperty,new Binding(nameof(SelectedDate),source:this,mode:BindingMode.TwoWay));Content=picker;}
    public DateTime? SelectedDate {get=>(DateTime?)GetValue(SelectedDateProperty);set=>SetValue(SelectedDateProperty,value);}
}
public class ResizablePanelGroup : Grid { }
public class ResizablePanel : ContentView { }
public class ResizableHandle : BoxView { public ResizableHandle(){WidthRequest=TailwindScale.ResourceNumber("TWSize1",4);this.Themed("BackgroundColor","ThemeResizeHandle");} }
public class ScrollArea : ScrollView { }
public class CommandPalette : ContentView
{
    public static readonly BindableProperty ItemsSourceProperty=BindableProperty.Create(nameof(ItemsSource),typeof(IEnumerable<string>),typeof(CommandPalette));
    public static readonly BindableProperty SelectedItemProperty=BindableProperty.Create(nameof(SelectedItem),typeof(string),typeof(CommandPalette),defaultBindingMode:BindingMode.TwoWay);
    public CommandPalette(){var list=new CollectionView{SelectionMode=SelectionMode.Single};list.SetBinding(ItemsView.ItemsSourceProperty,new Binding(nameof(ItemsSource),source:this));list.SetBinding(SelectableItemsView.SelectedItemProperty,new Binding(nameof(SelectedItem),source:this,mode:BindingMode.TwoWay));Content=list;}
    public IEnumerable<string>? ItemsSource {get=>(IEnumerable<string>?)GetValue(ItemsSourceProperty);set=>SetValue(ItemsSourceProperty,value);}
    public string? SelectedItem {get=>(string?)GetValue(SelectedItemProperty);set=>SetValue(SelectedItemProperty,value);}
}
public class CommandInput : SearchBar { public CommandInput()=>InputSizing.Apply(this); }
public class CommandList : VerticalStackLayout { }
public class CommandEmpty : Label { }
public class CommandGroup : VerticalStackLayout { }
public class CommandItem : Button { }
public class CommandSeparator : Separator { }
public class CommandShortcut : Label { }
public class ChartLegend : HorizontalStackLayout { }
public class ChartStyle : ContentView { }
