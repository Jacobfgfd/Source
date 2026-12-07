using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Sixteen {

// Small transport picker shown before the panel. Two cards, one choice, and the panel opens
// on the transport that was picked. Built in code so it needs no XAML and no theme.
static class Launcher {
    static readonly Color Bg=Color.FromRgb(0x07,0x0d,0x0c);
    static readonly Color CardBg=Color.FromRgb(0x10,0x1c,0x18);
    static readonly Color Text=Color.FromRgb(0xea,0xf3,0xf0);
    static readonly Color Dim=Color.FromRgb(0x93,0xaa,0xa4);
    static readonly Color Ice=Color.FromRgb(0x7d,0xd3,0xfc);
    static readonly Color Emerald=Color.FromRgb(0x34,0xd3,0x99);

    static int choice=-1;

    public static int Choose(){
        var window=Build();
        window.Loaded+=delegate{try{window.Activate();window.Focus();}catch{}};
        window.ShowDialog();
        return choice;
    }

    // Split from Choose so the layout can be rendered to a PNG without a message loop.
    public static Window Build(){
        var window=new Window{
            Width=452,Height=318,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,Topmost=true,
            ShowInTaskbar=false,Background=new SolidColorBrush(Bg),
            AllowsTransparency=false
        };
        window.SourceInitialized+=delegate{
            try{
                var helper=new WindowInteropHelper(window);
                int w=(int)window.Width,h=(int)window.Height;
                IntPtr region=Native.CreateRoundRectRgn(0,0,w+1,h+1,44,44);
                if(region!=IntPtr.Zero)Native.SetWindowRgn(helper.Handle,region,true);
            }catch{}
        };

        var root=new Grid{Margin=new Thickness(22,20,22,18),Background=new SolidColorBrush(Bg)};
        root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        root.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
        root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});

        var brand=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        brand.Children.Add(new TextBlock{Text="616WARE",FontFamily=new FontFamily("Segoe UI"),FontSize=17,FontWeight=FontWeights.Bold,Foreground=new SolidColorBrush(Text)});
        brand.Children.Add(new TextBlock{Text="  EXTERNAL",FontFamily=new FontFamily("Segoe UI"),FontSize=10,Foreground=new SolidColorBrush(Dim),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,3,0,0)});
        Grid.SetRow(brand,0);root.Children.Add(brand);

        var prompt=new TextBlock{Text="Choose a transport",FontFamily=new FontFamily("Segoe UI"),FontSize=11.5,Foreground=new SolidColorBrush(Dim),Margin=new Thickness(0,6,0,14)};
        Grid.SetRow(prompt,1);root.Children.Add(prompt);

        var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Top};
        Grid.SetRow(stack,2);root.Children.Add(stack);

        bool image=Kdrv.DriverPresent;
        bool secure=Kdrv.SecureBootOn();
        string kernelNote;
        if(!image)kernelNote="driver image missing — build kernel\\build.ps1";
        else if(secure)kernelNote="Secure Boot is on — the driver cannot load";
        else kernelNote="MmCopyVirtualMemory — needs an elevated install";

        stack.Children.Add(Card("KERNEL",kernelNote,Emerald,delegate{choice=1;window.Close();},!image));
        stack.Children.Add(Card("USERMODE","NtReadVirtualMemory — no driver, always works",Ice,delegate{choice=0;window.Close();},false));

        var hint=new TextBlock{
            Text="Esc to cancel  ·  drag to move",
            FontFamily=new FontFamily("Segoe UI"),FontSize=9.5,Foreground=new SolidColorBrush(Color.FromRgb(0x5d,0x73,0x70)),
            Margin=new Thickness(2,10,0,0)
        };
        Grid.SetRow(hint,3);root.Children.Add(hint);

        // Dragging is attached to the title strip, not the window. A window-level DragMove
        // takes mouse capture on press and swallows the release the cards need, which is why
        // clicking a card did nothing.
        brand.Background=Brushes.Transparent;
        brand.Cursor=Cursors.SizeAll;
        brand.MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){
            if(e.ButtonState==MouseButtonState.Pressed){try{window.DragMove();}catch{}}
        };

        window.Content=root;
        window.Tag=root;
        window.KeyDown+=delegate(object s,KeyEventArgs e){
            if(e.Key==Key.Escape){choice=-1;window.Close();}
            if(e.Key==Key.D1||e.Key==Key.NumPad1){choice=0;window.Close();}
            if(e.Key==Key.D2||e.Key==Key.NumPad2){choice=1;window.Close();}
        };
        return window;
    }

    static Border Card(string title,string subtitle,Color accent,Action pick,bool disabled){
        var border=new Border{
            CornerRadius=new CornerRadius(14),BorderThickness=new Thickness(1),
            BorderBrush=new SolidColorBrush(Color.FromArgb(0x33,0xff,0xff,0xff)),
            Background=new SolidColorBrush(CardBg),
            Margin=new Thickness(0,0,0,10),Padding=new Thickness(16,12,16,12),
            Cursor=disabled?Cursors.No:Cursors.Hand,Opacity=disabled?0.55:1.0
        };
        var grid=new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});

        var dot=new Border{
            Width=8,Height=8,CornerRadius=new CornerRadius(4),
            Background=new SolidColorBrush(accent),VerticalAlignment=VerticalAlignment.Center,
            Margin=new Thickness(0,0,14,0)
        };
        dot.Effect=new System.Windows.Media.Effects.DropShadowEffect{Color=accent,BlurRadius=14,ShadowDepth=0,Opacity=0.9};
        Grid.SetColumn(dot,0);grid.Children.Add(dot);

        var texts=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        texts.Children.Add(new TextBlock{Text=title,FontFamily=new FontFamily("Segoe UI"),FontSize=13,FontWeight=FontWeights.SemiBold,Foreground=new SolidColorBrush(Text)});
        texts.Children.Add(new TextBlock{Text=subtitle,FontFamily=new FontFamily("Segoe UI"),FontSize=10,Foreground=new SolidColorBrush(Dim),Margin=new Thickness(0,2,0,0),TextWrapping=TextWrapping.NoWrap});
        Grid.SetColumn(texts,1);grid.Children.Add(texts);

        var arrow=new TextBlock{Text="\u2192",FontFamily=new FontFamily("Segoe UI"),FontSize=14,Foreground=new SolidColorBrush(accent),VerticalAlignment=VerticalAlignment.Center,Opacity=0.0};
        Grid.SetColumn(arrow,2);grid.Children.Add(arrow);

        border.Child=grid;
        border.MouseEnter+=delegate{
            if(disabled)return;
            border.BorderBrush=new SolidColorBrush(Color.FromArgb(0x88,accent.R,accent.G,accent.B));
            border.Background=new SolidColorBrush(Color.FromRgb(0x14,0x24,0x1f));
            arrow.Opacity=1.0;
        };
        border.MouseLeave+=delegate{
            border.BorderBrush=new SolidColorBrush(Color.FromArgb(0x33,0xff,0xff,0xff));
            border.Background=new SolidColorBrush(CardBg);
            arrow.Opacity=0.0;
        };
        border.MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){
            if(disabled)return;
            e.Handled=true;
            // Closing inside the mouse handler tears the modal loop down mid-dispatch.
            border.Dispatcher.BeginInvoke(new Action(pick));
        };
        return border;
    }
}

}
