namespace EEE.Components.UI;

internal static class InputSizing
{
    public static void Apply(View input)
    {
        input.HorizontalOptions = LayoutOptions.Fill;
        input.MaximumWidthRequest = TailwindScale.ResourceNumber("TWMaxWidthSm", 384);
    }
}

public class Form : VerticalStackLayout { public Form()=>Spacing=12; }
public class FormField : ContentView { public FormField()=>InputSizing.Apply(this); public static readonly BindableProperty IsInvalidProperty=BindableProperty.Create(nameof(IsInvalid),typeof(bool),typeof(FormField),false); public bool IsInvalid {get=>(bool)GetValue(IsInvalidProperty);set=>SetValue(IsInvalidProperty,value);} }
public class FormLabel : ContentView { }
public class FormControl : ContentView { public FormControl()=>InputSizing.Apply(this); }
public class FormDescription : ContentView { }
public class FormMessage : Label { }
public class RadioGroup : VerticalStackLayout
{
    public static readonly BindableProperty SelectedValueProperty=BindableProperty.Create(nameof(SelectedValue),typeof(object),typeof(RadioGroup),defaultBindingMode:BindingMode.TwoWay);
    public RadioGroup()=>InputSizing.Apply(this);
    public object? SelectedValue {get=>GetValue(SelectedValueProperty);set=>SetValue(SelectedValueProperty,value);}
}
public class RadioGroupItem : RadioButton { public RadioGroupItem()=>InputSizing.Apply(this); }
public class Switch : ContentView
{
    public static readonly BindableProperty IsToggledProperty=BindableProperty.Create(nameof(IsToggled),typeof(bool),typeof(Switch),false,BindingMode.TwoWay);
    public Switch(){InputSizing.Apply(this);var native=new Microsoft.Maui.Controls.Switch();native.SetBinding(Microsoft.Maui.Controls.Switch.IsToggledProperty,new Binding(nameof(IsToggled),source:this,mode:BindingMode.TwoWay));Content=native;}
    public bool IsToggled {get=>(bool)GetValue(IsToggledProperty);set=>SetValue(IsToggledProperty,value);}
}
public class Slider : ContentView
{
    public static readonly BindableProperty ValueProperty=BindableProperty.Create(nameof(Value),typeof(double),typeof(Slider),0d,BindingMode.TwoWay);
    public Slider(){InputSizing.Apply(this);var native=new Microsoft.Maui.Controls.Slider();native.SetBinding(Microsoft.Maui.Controls.Slider.ValueProperty,new Binding(nameof(Value),source:this,mode:BindingMode.TwoWay));Content=native;}
    public double Value {get=>(double)GetValue(ValueProperty);set=>SetValue(ValueProperty,value);}
}
public class InputOtp : HorizontalStackLayout
{
    public static readonly BindableProperty LengthProperty=BindableProperty.Create(nameof(Length),typeof(int),typeof(InputOtp),6,propertyChanged:(b,o,n)=>((InputOtp)b).Build());
    public static readonly BindableProperty ValueProperty=BindableProperty.Create(nameof(Value),typeof(string),typeof(InputOtp),string.Empty,BindingMode.TwoWay);
    public int Length {get=>(int)GetValue(LengthProperty);set=>SetValue(LengthProperty,value);}
    public string Value {get=>(string)GetValue(ValueProperty);set=>SetValue(ValueProperty,value);}
    public InputOtp(){InputSizing.Apply(this);Build();}
    private void Build(){Children.Clear();for(int i=0;i<Math.Clamp(Length,1,12);i++){var entry=new Entry{WidthRequest=40,MaxLength=1,Keyboard=Keyboard.Numeric,HorizontalTextAlignment=TextAlignment.Center};entry.TextChanged+=(_,_)=>Value=string.Concat(Children.OfType<Entry>().Select(e=>e.Text));Children.Add(entry);}}
}
public class Toggle : CheckBox { public Toggle()=>InputSizing.Apply(this); }
public class ToggleGroup : HorizontalStackLayout { public ToggleGroup(){InputSizing.Apply(this);Spacing=4;} }
public class ToggleGroupItem : Toggle { }
