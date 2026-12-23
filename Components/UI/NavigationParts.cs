namespace EEE.Components.UI;

public class Accordion : VerticalStackLayout { }
public class AccordionItem : ContentView { public static readonly BindableProperty IsExpandedProperty=BindableProperty.Create(nameof(IsExpanded),typeof(bool),typeof(AccordionItem),false,BindingMode.TwoWay); public bool IsExpanded {get=>(bool)GetValue(IsExpandedProperty);set=>SetValue(IsExpandedProperty,value);} }
public class AccordionTrigger : Microsoft.Maui.Controls.Button { public AccordionItem? Item {get;set;} public AccordionTrigger()=>Clicked+=(_,_)=>{if(Item is not null)Item.IsExpanded=!Item.IsExpanded;}; }
public class AccordionContent : ContentView
{
    public static readonly BindableProperty ItemProperty=BindableProperty.Create(nameof(Item),typeof(AccordionItem),typeof(AccordionContent),propertyChanged:(b,o,n)=>((AccordionContent)b).Attach(o as AccordionItem,n as AccordionItem));
    public AccordionItem? Item {get=>(AccordionItem?)GetValue(ItemProperty);set=>SetValue(ItemProperty,value);}
    private void Attach(AccordionItem? oldItem,AccordionItem? newItem){if(oldItem is not null)oldItem.PropertyChanged-=OnItemChanged;if(newItem is not null){newItem.PropertyChanged+=OnItemChanged;IsVisible=newItem.IsExpanded;}else IsVisible=false;}
    private void OnItemChanged(object? sender,System.ComponentModel.PropertyChangedEventArgs e){if(e.PropertyName==nameof(AccordionItem.IsExpanded)&&sender is AccordionItem item)IsVisible=item.IsExpanded;}
}
public class Collapsible : ContentView
{
    public static readonly BindableProperty IsOpenProperty=BindableProperty.Create(nameof(IsOpen),typeof(bool),typeof(Collapsible),false,BindingMode.TwoWay,propertyChanged:(b,o,n)=>((Collapsible)b).Update());
    public static readonly BindableProperty TriggerProperty=BindableProperty.Create(nameof(Trigger),typeof(View),typeof(Collapsible),propertyChanged:(b,o,n)=>((Collapsible)b).Update());
    public static readonly BindableProperty PanelProperty=BindableProperty.Create(nameof(Panel),typeof(View),typeof(Collapsible),propertyChanged:(b,o,n)=>((Collapsible)b).Update());
    public bool IsOpen {get=>(bool)GetValue(IsOpenProperty);set=>SetValue(IsOpenProperty,value);}
    public View? Trigger {get=>(View?)GetValue(TriggerProperty);set=>SetValue(TriggerProperty,value);}
    public View? Panel {get=>(View?)GetValue(PanelProperty);set=>SetValue(PanelProperty,value);}
    private void Update(){if(Panel is not null)Panel.IsVisible=IsOpen;}
}
public class Breadcrumb : HorizontalStackLayout { public Breadcrumb()=>Spacing=8; }
public class BreadcrumbList : HorizontalStackLayout { public BreadcrumbList()=>Spacing=8; }
public class BreadcrumbItem : ContentView { }
public class BreadcrumbLink : ContentView { }
public class BreadcrumbPage : Label { }
public class BreadcrumbSeparator : Label { public BreadcrumbSeparator()=>Text="/"; }
public class Pagination : HorizontalStackLayout { public Pagination(){Spacing=4;HorizontalOptions=LayoutOptions.Center;} }
public class PaginationContent : HorizontalStackLayout { public PaginationContent()=>Spacing=4; }
public class PaginationItem : ContentView { }
public class PaginationLink : Button { }
public class PaginationPrevious : Button { public PaginationPrevious()=>Text="Previous"; }
public class PaginationNext : Button { public PaginationNext()=>Text="Next"; }
public class PaginationEllipsis : Label { public PaginationEllipsis()=>Text="…"; }
public class Menubar : HorizontalStackLayout { public Menubar()=>Spacing=4; }
public class MenubarMenu : ContentView { }
public class MenubarTrigger : Button { }
public class MenubarContent : VerticalStackLayout { }
public class MenubarItem : Button { }
public class MenubarSeparator : Separator { }
public class NavigationMenu : HorizontalStackLayout { public NavigationMenu()=>Spacing=8; }
public class NavigationMenuList : HorizontalStackLayout { public NavigationMenuList()=>Spacing=6; }
public class NavigationMenuItem : ContentView { }
public class NavigationMenuTrigger : Button { }
public class NavigationMenuContent : ContentView { }
public class NavigationMenuLink : ContentView { }
public class NavigationMenuViewport : ContentView { }
public class NavigationMenuIndicator : BoxView { public NavigationMenuIndicator(){WidthRequest=6;HeightRequest=6;} }
public class SidebarProvider : ContentView { }
public class Sidebar : ContentView { }
public class SidebarHeader : ContentView { }
public class SidebarContent : VerticalStackLayout { }
public class SidebarFooter : ContentView { }
public class SidebarMenu : VerticalStackLayout { }
public class SidebarMenuItem : ContentView { }
public class SidebarMenuButton : Button { }
public class SidebarInset : ContentView { }
