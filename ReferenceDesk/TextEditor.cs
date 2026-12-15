using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
namespace ReferenceDesk;
public static class TextEditor
{
    public static bool Edit(Window? owner,BoardItem item)
    {
        var window=new Window{Title="文本 / 便签",Owner=owner,Width=480,Height=440,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var panel=new StackPanel{Margin=new Thickness(14)};window.Content=panel;
        var text=new TextBox{Text=item.Text,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,Height=175,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};panel.Children.Add(text);
        InputMethod.SetIsInputMethodEnabled(text, true);
        panel.Children.Add(new TextBlock{Text="文字大小（8–160）"});var size=new Slider{Minimum=8,Maximum=160,Value=item.FontSize,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(8)};panel.Children.Add(size);
        var sizeLabel=new TextBlock{Text=$"{size.Value:0} px"};panel.Children.Add(sizeLabel);size.ValueChanged+=(_,_)=>sizeLabel.Text=$"{size.Value:0} px";
        string foreground=item.TextColor,background=item.BackgroundColor;
        var row=new WrapPanel();panel.Children.Add(row);
        row.Children.Add(MainWindow.Button("文字颜色",(_,_)=>{var picker=new ColorPicker(foreground){Owner=window};if(picker.ShowDialog()==true)foreground=picker.SelectedHex;}));
        var fill=new CheckBox{Content="便签背景",IsChecked=background!="Transparent"};row.Children.Add(fill);
        row.Children.Add(MainWindow.Button("背景颜色",(_,_)=>{var picker=new ColorPicker(background=="Transparent"?"#3C4835":background){Owner=window};if(picker.ShowDialog()==true){background=picker.SelectedHex;fill.IsChecked=true;}}));
        panel.Children.Add(MainWindow.Button("保存文本",(_,_)=>{if(string.IsNullOrWhiteSpace(text.Text)){DeskDialog.Show(window,"请输入文字。");return;}item.Text=text.Text;item.FontSize=size.Value;item.TextColor=foreground;item.BackgroundColor=fill.IsChecked==true?(background=="Transparent"?"#3C4835":background):"Transparent";window.DialogResult=true;}));
        window.Loaded+=(_,_)=>text.Focus();return window.ShowDialog()==true;
    }
}
