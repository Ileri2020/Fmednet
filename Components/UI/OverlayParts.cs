namespace EEE.Components.UI;

public class AlertDialog : Dialog { }
public class AlertDialogTrigger : DialogTrigger { }
public class AlertDialogContent : DialogContent { }
public class AlertDialogHeader : DialogHeader { }
public class AlertDialogFooter : DialogFooter { }
public class AlertDialogTitle : DialogTitle { }
public class AlertDialogDescription : DialogDescription { }
public class AlertDialogAction : Button { }
public class AlertDialogCancel : Button { }
public class ContextMenu : ContentView { }
public class ContextMenuTrigger : ContentView { }
public class ContextMenuContent : VerticalStackLayout { }
public class ContextMenuItem : Button { }
public class ContextMenuSeparator : Separator { }
public class DropdownMenu : ContentView
{
    public static readonly BindableProperty IsOpenProperty =
        BindableProperty.Create(
            nameof(IsOpen),
            typeof(bool),
            typeof(DropdownMenu),
            false,
            propertyChanged: (bindable, _, value) => ((DropdownMenu)bindable).IsVisible = (bool)value);

    public DropdownMenu() => IsVisible = IsOpen;

    public bool IsOpen
    {
        get => (bool)GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }
}
public class DropdownMenuTrigger : ContentView { }
public class DropdownMenuContent : VerticalStackLayout { }
public class DropdownMenuItem : Button { }
public class DropdownMenuCheckboxItem : CheckBox { }
public class DropdownMenuRadioGroup : RadioGroup { }
public class DropdownMenuRadioItem : RadioGroupItem { }
public class DropdownMenuLabel : Label { }
public class DropdownMenuSeparator : Separator { }
public class DropdownMenuShortcut : Label { }
public class Popover : ContentView { public static readonly BindableProperty IsOpenProperty=BindableProperty.Create(nameof(IsOpen),typeof(bool),typeof(Popover),false,BindingMode.TwoWay); public bool IsOpen {get=>(bool)GetValue(IsOpenProperty);set=>SetValue(IsOpenProperty,value);} }
public class PopoverTrigger : ContentView { }
public class PopoverContent : ContentView { }
public class Tooltip : ContentView { public static readonly BindableProperty TextProperty=BindableProperty.Create(nameof(Text),typeof(string),typeof(Tooltip),string.Empty); public string Text {get=>(string)GetValue(TextProperty);set=>SetValue(TextProperty,value);} }
public class TooltipTrigger : ContentView { }
public class TooltipContent : ContentView { }
public class ModeToggle : Button { public ModeToggle()=>Text="Theme"; }
