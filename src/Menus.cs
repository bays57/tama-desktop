using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace NagiDesk
{
    // One look for the menus of the chat and the desktop pet.
    internal static class Menus
    {
        // Only static, application-owned markup is parsed. Keep native menu keyboard behaviour.
        static readonly ResourceDictionary Look=(ResourceDictionary)XamlReader.Parse(@"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style x:Key='sheet' TargetType='Border'>
    <Setter Property='Margin' Value='6,2,10,12'/>
    <Setter Property='Padding' Value='5'/>
    <Setter Property='Background' Value='#FFFEFA'/>
    <Setter Property='BorderBrush' Value='#CAC0CA'/>
    <Setter Property='BorderThickness' Value='1'/>
    <Setter Property='CornerRadius' Value='10'/>
    <Setter Property='Effect'>
      <Setter.Value><DropShadowEffect Color='#142A34' Opacity='.2' BlurRadius='10' ShadowDepth='2' Direction='270'/></Setter.Value>
    </Setter>
  </Style>
  <Style x:Key='menu' TargetType='ContextMenu'>
    <Setter Property='HasDropShadow' Value='False'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ContextMenu'>
          <Border Style='{StaticResource sheet}'>
            <ScrollViewer VerticalScrollBarVisibility='Auto' Focusable='False'>
              <ItemsPresenter KeyboardNavigation.DirectionalNavigation='Cycle'/>
            </ScrollViewer>
          </Border>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style x:Key='row' TargetType='MenuItem'>
    <Setter Property='Foreground' Value='#292F4B'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='MenuItem'>
          <Grid Background='Transparent'>
            <Border x:Name='row' CornerRadius='6' Padding='11,6,11,7' MinWidth='150'>
              <DockPanel>
                <Path x:Name='more' DockPanel.Dock='Right' Margin='20,1,0,0' VerticalAlignment='Center' Visibility='Collapsed'
                      Stroke='#5B627D' StrokeThickness='1.3' Data='M0,0 L4,4 L0,8'/>
                <Path x:Name='check' DockPanel.Dock='Right' Margin='20,1,0,0' VerticalAlignment='Center' Visibility='Collapsed'
                      Stroke='#444E7D' StrokeThickness='2' Data='M0,4 L4,8 L11,0'/>
                <ContentPresenter ContentSource='Header' VerticalAlignment='Center'/>
              </DockPanel>
            </Border>
            <Popup x:Name='PART_Popup' Placement='Right' HorizontalOffset='-4' VerticalOffset='-8' AllowsTransparency='True' Focusable='False'
                   IsOpen='{Binding IsSubmenuOpen, RelativeSource={RelativeSource TemplatedParent}}'>
              <Border Style='{StaticResource sheet}'>
                <ScrollViewer VerticalScrollBarVisibility='Auto' Focusable='False'>
                  <ItemsPresenter KeyboardNavigation.DirectionalNavigation='Cycle'/>
                </ScrollViewer>
              </Border>
            </Popup>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='row' Property='Background' Value='#E4E6F7'/></Trigger>
            <Trigger Property='HasItems' Value='True'><Setter TargetName='more' Property='Visibility' Value='Visible'/></Trigger>
            <Trigger Property='IsChecked' Value='True'><Setter TargetName='check' Property='Visibility' Value='Visible'/></Trigger>
            <Trigger Property='IsEnabled' Value='False'><Setter TargetName='row' Property='Opacity' Value='.43'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style x:Key='line' TargetType='Separator'>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Separator'><Border Height='1' Margin='11,5' Background='#E3DEE8'/></ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
</ResourceDictionary>");

        internal static ContextMenu Create()
        {
            return new ContextMenu{Style=(Style)Look["menu"],FontFamily=Chat.Face,FontSize=13};
        }
        internal static MenuItem Item(string name,Action act,bool enabled=true)
        {
            var item=new MenuItem{Header=name,Style=(Style)Look["row"],IsEnabled=enabled};
            if(act!=null)item.Click+=delegate{act();};
            return item;
        }
        internal static MenuItem Toggle(string name,Action act,bool on,bool enabled=true)
        {
            var item=Item(name,act,enabled);item.IsCheckable=true;item.IsChecked=on;
            return item;
        }
        internal static MenuItem Group(string name,params Control[] items)
        {
            var group=Item(name,null);
            foreach(var item in items)if(item!=null)group.Items.Add(item);
            return group;
        }
        internal static Separator Line(){return new Separator{Style=(Style)Look["line"]};}
    }
}
