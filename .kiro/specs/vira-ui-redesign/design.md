# Design Document: VIRA UI Redesign

## Overview

This design document specifies the technical implementation for redesigning VIRA's user interface using Uno Platform (C#/XAML) to match the modern design from the "AI Assistant Mobile UI" reference. The implementation will recreate the exact visual design, animations, and user experience while maintaining VIRA's existing service architecture.

The design follows a component-based architecture with reusable XAML resources, custom controls, and animation storyboards. All UI components will be implemented as UserControls or custom controls inheriting from Uno Platform base classes.

### Key Design Principles

1. **Resource-Driven Styling**: All colors, brushes, and styles defined in XAML Resource Dictionaries
2. **Component Reusability**: Shared UI elements implemented as reusable UserControls
3. **Animation Performance**: GPU-accelerated animations using CompositionAnimations where possible
4. **MVVM Pattern**: ViewModels for all screens with data binding
5. **Responsive Layout**: Adaptive layouts using Grid, StackPanel, and relative sizing

## Architecture

### Project Structure

```
VIRA.Shared/
├── Resources/
│   ├── Colors.xaml              # Color definitions
│   ├── Brushes.xaml             # Gradient and solid brushes
│   ├── Typography.xaml          # Text styles
│   ├── Styles.xaml              # Control styles
│   └── Animations.xaml          # Reusable storyboards
├── Views/
│   ├── MainChatView.xaml        # Main chat screen
│   ├── VoiceActiveView.xaml     # Voice interaction screen
│   └── Components/
│       ├── MessageBubble.xaml   # Chat message component
│       ├── QuickActionBar.xaml  # Quick action buttons
│       ├── ChatInputArea.xaml   # Input controls
│       ├── VoiceOrb.xaml        # Animated voice orb
│       ├── WaveformVisualizer.xaml  # Audio waveform
│       ├── WeatherCard.xaml     # Weather display
│       ├── NewsCard.xaml        # News display
│       ├── ScheduleCard.xaml    # Schedule display
│       ├── LoadingIndicator.xaml    # Typing indicator
│       ├── ChatHistorySidebar.xaml  # History panel
│       └── PermissionDialog.xaml    # Permission request
├── ViewModels/
│   ├── MainChatViewModel.cs     # Main chat logic
│   └── VoiceActiveViewModel.cs  # Voice mode logic
└── Controls/
    └── AmbientBackground.cs     # Custom gradient background
```


### Technology Stack

- **UI Framework**: Uno Platform 5.x (C#/XAML)
- **Target Platform**: Android (API 21+)
- **Animation**: Uno.UI.Composition APIs + XAML Storyboards
- **Data Binding**: MVVM with INotifyPropertyChanged
- **Navigation**: Uno.Extensions.Navigation
- **Dependency Injection**: Microsoft.Extensions.DependencyInjection

## Components and Interfaces

### 1. Color System (Colors.xaml)

The color system defines all color values as StaticResource entries in a ResourceDictionary.

**Color Definitions:**

```xml
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
    <!-- Background Colors -->
    <Color x:Key="PrimaryBackgroundColor">#101622</Color>
    <Color x:Key="VoiceBackgroundColor">#101f22</Color>
    <Color x:Key="CardBackgroundColor">#FFFFFF</Color>
    
    <!-- Accent Colors -->
    <Color x:Key="AccentPurpleColor">#8b5cf6</Color>
    <Color x:Key="AccentCyanColor">#25d1f4</Color>
    <Color x:Key="AccentLightPurpleColor">#a855f7</Color>
    <Color x:Key="AccentLighterPurpleColor">#c084fc</Color>
    <Color x:Key="AccentIndigoColor">#6366f1</Color>
    
    <!-- Text Colors -->
    <Color x:Key="TextPrimaryColor">#FFFFFF</Color>
    <Color x:Key="TextSecondaryColor">#e2e8f0</Color>
    <Color x:Key="TextTertiaryColor">#94a3b8</Color>
    <Color x:Key="TextMutedColor">#64748b</Color>
    <Color x:Key="TextDimColor">#475569</Color>
    
    <!-- Semantic Colors -->
    <Color x:Key="SuccessColor">#22c55e</Color>
    <Color x:Key="ErrorColor">#ef4444</Color>
    <Color x:Key="WarningColor">#eab308</Color>
    
    <!-- Opacity Variants (for overlays) -->
    <Color x:Key="WhiteOverlay5">#0DFFFFFF</Color>   <!-- 5% white -->
    <Color x:Key="WhiteOverlay8">#14FFFFFF</Color>   <!-- 8% white -->
    <Color x:Key="WhiteOverlay10">#1AFFFFFF</Color>  <!-- 10% white -->
    <Color x:Key="WhiteOverlay15">#26FFFFFF</Color>  <!-- 15% white -->
    <Color x:Key="WhiteOverlay20">#33FFFFFF</Color>  <!-- 20% white -->
    
    <!-- Solid Color Brushes -->
    <SolidColorBrush x:Key="PrimaryBackgroundBrush" Color="{StaticResource PrimaryBackgroundColor}"/>
    <SolidColorBrush x:Key="AccentPurpleBrush" Color="{StaticResource AccentPurpleColor}"/>
    <SolidColorBrush x:Key="TextPrimaryBrush" Color="{StaticResource TextPrimaryColor}"/>
    <!-- ... additional brushes ... -->
</ResourceDictionary>
```


### 2. Gradient Brushes (Brushes.xaml)

Gradient brushes for backgrounds, buttons, and effects.

**Brush Definitions:**

```xml
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
    <!-- Purple Gradient (for send button, voice orb) -->
    <LinearGradientBrush x:Key="PurpleGradientBrush" StartPoint="0,0" EndPoint="1,1">
        <GradientStop Color="#8b5cf6" Offset="0"/>
        <GradientStop Color="#7c3aed" Offset="1"/>
    </LinearGradientBrush>
    
    <!-- Indigo-Purple Gradient (for action buttons) -->
    <LinearGradientBrush x:Key="IndigoPurpleGradientBrush" StartPoint="0,0" EndPoint="1,1">
        <GradientStop Color="#6366f1" Offset="0"/>
        <GradientStop Color="#9333ea" Offset="1"/>
    </LinearGradientBrush>
    
    <!-- Cyan-Purple Gradient (for voice orb, loading indicator) -->
    <LinearGradientBrush x:Key="CyanPurpleGradientBrush" StartPoint="0,0" EndPoint="1,1">
        <GradientStop Color="#25d1f4" Offset="0"/>
        <GradientStop Color="#c084fc" Offset="1"/>
    </LinearGradientBrush>
    
    <!-- Ambient Gradient 1 (purple glow) -->
    <RadialGradientBrush x:Key="AmbientPurpleGlowBrush" Center="0.5,0.5" RadiusX="0.5" RadiusY="0.5">
        <GradientStop Color="#338b5cf6" Offset="0"/>  <!-- 20% opacity -->
        <GradientStop Color="#008b5cf6" Offset="1"/>  <!-- 0% opacity -->
    </RadialGradientBrush>
    
    <!-- Ambient Gradient 2 (light purple glow) -->
    <RadialGradientBrush x:Key="AmbientLightPurpleGlowBrush" Center="0.5,0.5" RadiusX="0.5" RadiusY="0.5">
        <GradientStop Color="#1Aa855f7" Offset="0"/>  <!-- 10% opacity -->
        <GradientStop Color="#00a855f7" Offset="1"/>  <!-- 0% opacity -->
    </RadialGradientBrush>
    
    <!-- Input Area Gradient (bottom fade) -->
    <LinearGradientBrush x:Key="InputAreaGradientBrush" StartPoint="0,0" EndPoint="0,1">
        <GradientStop Color="#00101622" Offset="0"/>  <!-- transparent -->
        <GradientStop Color="#F2101622" Offset="0.3"/>  <!-- 95% opacity -->
        <GradientStop Color="#101622" Offset="1"/>  <!-- solid -->
    </LinearGradientBrush>
    
    <!-- Voice Orb Inner Gradient -->
    <LinearGradientBrush x:Key="VoiceOrbInnerGradientBrush" StartPoint="0,0" EndPoint="1,1">
        <GradientStop Color="#4025d1f4" Offset="0"/>  <!-- 25% cyan -->
        <GradientStop Color="#40a855f7" Offset="1"/>  <!-- 25% purple -->
    </LinearGradientBrush>
    
    <!-- Voice Orb Outer Gradient -->
    <LinearGradientBrush x:Key="VoiceOrbOuterGradientBrush" StartPoint="0,0" EndPoint="1,1">
        <GradientStop Color="#1A25d1f4" Offset="0"/>  <!-- 10% cyan -->
        <GradientStop Color="#1Aa855f7" Offset="1"/>  <!-- 10% purple -->
    </LinearGradientBrush>
</ResourceDictionary>
```


### 3. Typography System (Typography.xaml)

Text styles for consistent typography throughout the app.

**Style Definitions:**

```xml
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
    <!-- Base Font Family -->
    <FontFamily x:Key="PrimaryFontFamily">Segoe UI, Roboto, sans-serif</FontFamily>
    
    <!-- Heading Styles -->
    <Style x:Key="H1TextStyle" TargetType="TextBlock">
        <Setter Property="FontFamily" Value="{StaticResource PrimaryFontFamily}"/>
        <Setter Property="FontSize" Value="24"/>
        <Setter Property="FontWeight" Value="Medium"/>
        <Setter Property="LineHeight" Value="36"/>
        <Setter Property="Foreground" Value="{StaticResource TextPrimaryBrush}"/>
    </Style>
    
    <Style x:Key="H2TextStyle" TargetType="TextBlock">
        <Setter Property="FontFamily" Value="{StaticResource PrimaryFontFamily}"/>
        <Setter Property="FontSize" Value="20"/>
        <Setter Property="FontWeight" Value="Medium"/>
        <Setter Property="LineHeight" Value="30"/>
        <Setter Property="Foreground" Value="{StaticResource TextPrimaryBrush}"/>
    </Style>
    
    <Style x:Key="H3TextStyle" TargetType="TextBlock">
        <Setter Property="FontFamily" Value="{StaticResource PrimaryFontFamily}"/>
        <Setter Property="FontSize" Value="18"/>
        <Setter Property="FontWeight" Value="Medium"/>
        <Setter Property="LineHeight" Value="27"/>
        <Setter Property="Foreground" Value="{StaticResource TextPrimaryBrush}"/>
    </Style>
    
    <!-- Body Text Styles -->
    <Style x:Key="BodyTextStyle" TargetType="TextBlock">
        <Setter Property="FontFamily" Value="{StaticResource PrimaryFontFamily}"/>
        <Setter Property="FontSize" Value="15"/>
        <Setter Property="FontWeight" Value="Normal"/>
        <Setter Property="LineHeight" Value="22.5"/>
        <Setter Property="Foreground" Value="{StaticResource TextSecondaryBrush}"/>
    </Style>
    
    <Style x:Key="SmallTextStyle" TargetType="TextBlock">
        <Setter Property="FontFamily" Value="{StaticResource PrimaryFontFamily}"/>
        <Setter Property="FontSize" Value="13"/>
        <Setter Property="FontWeight" Value="Normal"/>
        <Setter Property="LineHeight" Value="19.5"/>
        <Setter Property="Foreground" Value="{StaticResource TextTertiaryBrush}"/>
    </Style>
    
    <Style x:Key="TinyTextStyle" TargetType="TextBlock">
        <Setter Property="FontFamily" Value="{StaticResource PrimaryFontFamily}"/>
        <Setter Property="FontSize" Value="11"/>
        <Setter Property="FontWeight" Value="Normal"/>
        <Setter Property="LineHeight" Value="16.5"/>
        <Setter Property="Foreground" Value="{StaticResource TextMutedBrush}"/>
    </Style>
    
    <!-- Label Styles -->
    <Style x:Key="LabelTextStyle" TargetType="TextBlock">
        <Setter Property="FontFamily" Value="{StaticResource PrimaryFontFamily}"/>
        <Setter Property="FontSize" Value="11"/>
        <Setter Property="FontWeight" Value="SemiBold"/>
        <Setter Property="CharacterSpacing" Value="30"/>  <!-- 0.3em letter-spacing -->
        <Setter Property="TextTransform" Value="Uppercase"/>
        <Setter Property="Foreground" Value="{StaticResource TextTertiaryBrush}"/>
    </Style>
    
    <!-- Message Bubble Text -->
    <Style x:Key="MessageTextStyle" TargetType="TextBlock">
        <Setter Property="FontFamily" Value="{StaticResource PrimaryFontFamily}"/>
        <Setter Property="FontSize" Value="15"/>
        <Setter Property="FontWeight" Value="Normal"/>
        <Setter Property="LineHeight" Value="22.5"/>
        <Setter Property="TextWrapping" Value="Wrap"/>
    </Style>
    
    <!-- Timestamp Text -->
    <Style x:Key="TimestampTextStyle" TargetType="TextBlock">
        <Setter Property="FontFamily" Value="{StaticResource PrimaryFontFamily}"/>
        <Setter Property="FontSize" Value="10"/>
        <Setter Property="FontWeight" Value="Normal"/>
        <Setter Property="Foreground" Value="{StaticResource TextDimBrush}"/>
    </Style>
</ResourceDictionary>
```


### 4. Control Styles (Styles.xaml)

Reusable styles for buttons, containers, and other controls.

**Button Styles:**

```xml
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
    <!-- Icon Button Style (for header buttons) -->
    <Style x:Key="IconButtonStyle" TargetType="Button">
        <Setter Property="Width" Value="36"/>
        <Setter Property="Height" Value="36"/>
        <Setter Property="Background" Value="Transparent"/>
        <Setter Property="BorderThickness" Value="0"/>
        <Setter Property="CornerRadius" Value="12"/>
        <Setter Property="Padding" Value="0"/>
        <Setter Property="HorizontalContentAlignment" Value="Center"/>
        <Setter Property="VerticalContentAlignment" Value="Center"/>
        <Setter Property="Template">
            <Setter.Value>
                <ControlTemplate TargetType="Button">
                    <Grid Background="{TemplateBinding Background}" 
                          CornerRadius="{TemplateBinding CornerRadius}">
                        <VisualStateManager.VisualStateGroups>
                            <VisualStateGroup x:Name="CommonStates">
                                <VisualState x:Name="Normal"/>
                                <VisualState x:Name="PointerOver">
                                    <VisualState.Setters>
                                        <Setter Target="RootGrid.Background" Value="{StaticResource WhiteOverlay5Brush}"/>
                                    </VisualState.Setters>
                                </VisualState>
                                <VisualState x:Name="Pressed">
                                    <VisualState.Setters>
                                        <Setter Target="RootGrid.Scale" Value="0.92,0.92,1"/>
                                    </VisualState.Setters>
                                </VisualState>
                            </VisualStateGroup>
                        </VisualStateManager.VisualStateGroups>
                        <ContentPresenter x:Name="ContentPresenter"
                                        HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}"
                                        VerticalAlignment="{TemplateBinding VerticalContentAlignment}"/>
                    </Grid>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>
    
    <!-- Quick Action Button Style -->
    <Style x:Key="QuickActionButtonStyle" TargetType="Button">
        <Setter Property="Background" Value="{StaticResource WhiteOverlay5Brush}"/>
        <Setter Property="BorderBrush" Value="{StaticResource WhiteOverlay10Brush}"/>
        <Setter Property="BorderThickness" Value="1"/>
        <Setter Property="CornerRadius" Value="16"/>
        <Setter Property="Padding" Value="14,6"/>
        <Setter Property="Height" Value="32"/>
        <Setter Property="Template">
            <Setter.Value>
                <ControlTemplate TargetType="Button">
                    <Border Background="{TemplateBinding Background}"
                            BorderBrush="{TemplateBinding BorderBrush}"
                            BorderThickness="{TemplateBinding BorderThickness}"
                            CornerRadius="{TemplateBinding CornerRadius}"
                            Padding="{TemplateBinding Padding}">
                        <VisualStateManager.VisualStateGroups>
                            <VisualStateGroup x:Name="CommonStates">
                                <VisualState x:Name="Normal"/>
                                <VisualState x:Name="PointerOver">
                                    <VisualState.Setters>
                                        <Setter Target="RootBorder.Background" Value="{StaticResource WhiteOverlay10Brush}"/>
                                    </VisualState.Setters>
                                </VisualState>
                                <VisualState x:Name="Pressed">
                                    <VisualState.Setters>
                                        <Setter Target="RootBorder.Scale" Value="0.93,0.93,1"/>
                                    </VisualState.Setters>
                                </VisualState>
                            </VisualStateGroup>
                        </VisualStateManager.VisualStateGroups>
                        <StackPanel Orientation="Horizontal" Spacing="6">
                            <ContentPresenter/>
                        </StackPanel>
                    </Border>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>
    
    <!-- Primary Action Button (Send, Voice) -->
    <Style x:Key="PrimaryActionButtonStyle" TargetType="Button">
        <Setter Property="Width" Value="40"/>
        <Setter Property="Height" Value="40"/>
        <Setter Property="Background" Value="{StaticResource PurpleGradientBrush}"/>
        <Setter Property="BorderThickness" Value="0"/>
        <Setter Property="CornerRadius" Value="20"/>
        <Setter Property="Padding" Value="0"/>
        <Setter Property="Template">
            <Setter.Value>
                <ControlTemplate TargetType="Button">
                    <Grid>
                        <Ellipse Fill="{TemplateBinding Background}">
                            <Ellipse.Shadow>
                                <ThemeShadow/>
                            </Ellipse.Shadow>
                        </Ellipse>
                        <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
                        <VisualStateManager.VisualStateGroups>
                            <VisualStateGroup x:Name="CommonStates">
                                <VisualState x:Name="Normal"/>
                                <VisualState x:Name="Pressed">
                                    <VisualState.Setters>
                                        <Setter Target="RootGrid.Scale" Value="0.90,0.90,1"/>
                                    </VisualState.Setters>
                                </VisualState>
                                <VisualState x:Name="Disabled">
                                    <VisualState.Setters>
                                        <Setter Target="RootGrid.Opacity" Value="0.4"/>
                                    </VisualState.Setters>
                                </VisualState>
                            </VisualStateGroup>
                        </VisualStateManager.VisualStateGroups>
                    </Grid>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>
</ResourceDictionary>
```


### 5. Message Bubble Component

The MessageBubble is a UserControl that displays chat messages with role-specific styling.

**MessageBubble.xaml:**

```xml
<UserControl x:Class="VIRA.Shared.Views.Components.MessageBubble"
             xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
    
    <Grid x:Name="RootGrid" MaxWidth="340" HorizontalAlignment="{x:Bind Alignment, Mode=OneWay}">
        <!-- Sender Label -->
        <TextBlock x:Name="SenderLabel" 
                   Text="{x:Bind SenderName, Mode=OneWay}"
                   Style="{StaticResource TinyTextStyle}"
                   Margin="4,0,0,4"
                   HorizontalAlignment="{x:Bind LabelAlignment, Mode=OneWay}"/>
        
        <!-- Message Container -->
        <Border x:Name="MessageContainer"
                Background="{x:Bind BackgroundBrush, Mode=OneWay}"
                BorderBrush="{x:Bind BorderBrush, Mode=OneWay}"
                BorderThickness="{x:Bind BorderThickness, Mode=OneWay}"
                CornerRadius="{x:Bind CornerRadius, Mode=OneWay}"
                Padding="14"
                Margin="0,20,0,0">
            <Border.Shadow>
                <ThemeShadow/>
            </Border.Shadow>
            
            <!-- Message Content -->
            <ContentPresenter Content="{x:Bind MessageContent, Mode=OneWay}"/>
        </Border>
        
        <!-- Timestamp -->
        <TextBlock x:Name="TimestampLabel"
                   Text="{x:Bind Timestamp, Mode=OneWay}"
                   Style="{StaticResource TimestampTextStyle}"
                   Margin="4,4,0,0"
                   VerticalAlignment="Bottom"
                   HorizontalAlignment="{x:Bind LabelAlignment, Mode=OneWay}"/>
    </Grid>
</UserControl>
```

**MessageBubble.xaml.cs:**

```csharp
public sealed partial class MessageBubble : UserControl
{
    public static readonly DependencyProperty MessageRoleProperty =
        DependencyProperty.Register(nameof(MessageRole), typeof(MessageRole), 
            typeof(MessageBubble), new PropertyMetadata(MessageRole.AI, OnMessageRoleChanged));
    
    public MessageRole MessageRole
    {
        get => (MessageRole)GetValue(MessageRoleProperty);
        set => SetValue(MessageRoleProperty, value);
    }
    
    public string SenderName => MessageRole == MessageRole.User ? "You" : "Vira";
    
    public HorizontalAlignment Alignment => 
        MessageRole == MessageRole.User ? HorizontalAlignment.Right : HorizontalAlignment.Left;
    
    public HorizontalAlignment LabelAlignment => 
        MessageRole == MessageRole.User ? HorizontalAlignment.Right : HorizontalAlignment.Left;
    
    public Brush BackgroundBrush => MessageRole == MessageRole.User 
        ? (Brush)Application.Current.Resources["AccentPurpleBrush"]
        : new SolidColorBrush(Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF)); // 5% white
    
    public Brush BorderBrush => MessageRole == MessageRole.User
        ? new SolidColorBrush(Colors.Transparent)
        : new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)); // 8% white
    
    public Thickness BorderThickness => MessageRole == MessageRole.User 
        ? new Thickness(0) 
        : new Thickness(1);
    
    public CornerRadius CornerRadius => MessageRole == MessageRole.User
        ? new CornerRadius(16, 16, 16, 2)  // top-left, top-right, bottom-right, bottom-left
        : new CornerRadius(16, 16, 2, 16);
    
    private static void OnMessageRoleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (MessageBubble)d;
        control.AnimateIn();
    }
    
    private async void AnimateIn()
    {
        // Entrance animation: fade + slide up + scale
        var compositor = ElementCompositionPreview.GetElementVisual(this).Compositor;
        var visual = ElementCompositionPreview.GetElementVisual(RootGrid);
        
        var fadeAnimation = compositor.CreateScalarKeyFrameAnimation();
        fadeAnimation.InsertKeyFrame(0f, 0f);
        fadeAnimation.InsertKeyFrame(1f, 1f);
        fadeAnimation.Duration = TimeSpan.FromMilliseconds(280);
        
        var slideAnimation = compositor.CreateVector3KeyFrameAnimation();
        slideAnimation.InsertKeyFrame(0f, new Vector3(0, 12, 0));
        slideAnimation.InsertKeyFrame(1f, new Vector3(0, 0, 0));
        slideAnimation.Duration = TimeSpan.FromMilliseconds(280);
        
        var scaleAnimation = compositor.CreateVector3KeyFrameAnimation();
        scaleAnimation.InsertKeyFrame(0f, new Vector3(0.96f, 0.96f, 1f));
        scaleAnimation.InsertKeyFrame(1f, new Vector3(1f, 1f, 1f));
        scaleAnimation.Duration = TimeSpan.FromMilliseconds(280);
        
        visual.StartAnimation("Opacity", fadeAnimation);
        visual.StartAnimation("Offset", slideAnimation);
        visual.StartAnimation("Scale", scaleAnimation);
    }
}

public enum MessageRole
{
    User,
    AI
}
```


### 6. Main Chat Screen Layout

The MainChatView is the primary screen showing conversation history and input controls.

**MainChatView.xaml Structure:**

```xml
<Page x:Class="VIRA.Shared.Views.MainChatView"
      xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
      xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
      xmlns:controls="using:VIRA.Shared.Views.Components"
      Background="{StaticResource PrimaryBackgroundBrush}">
    
    <Grid>
        <!-- Ambient Background Layer (z-index 0) -->
        <controls:AmbientBackground/>
        
        <!-- Main Content Layer (z-index 1) -->
        <Grid>
            <Grid.RowDefinitions>
                <RowDefinition Height="Auto"/>  <!-- Header -->
                <RowDefinition Height="*"/>     <!-- Messages -->
                <RowDefinition Height="Auto"/>  <!-- Input Area -->
            </Grid.RowDefinitions>
            
            <!-- Header -->
            <Border Grid.Row="0" 
                    Background="#99101622"  <!-- 60% opacity -->
                    BorderBrush="{StaticResource WhiteOverlay5Brush}"
                    BorderThickness="0,0,0,1">
                <Border.BackdropMaterial>
                    <AcrylicBrush TintColor="#101622" TintOpacity="0.6" BlurAmount="20"/>
                </Border.BackdropMaterial>
                
                <Grid Height="64" Padding="20,0">
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition Width="Auto"/>
                        <ColumnDefinition Width="*"/>
                        <ColumnDefinition Width="Auto"/>
                    </Grid.ColumnDefinitions>
                    
                    <!-- Menu Button -->
                    <Button Grid.Column="0" 
                            Style="{StaticResource IconButtonStyle}"
                            Command="{x:Bind ViewModel.OpenSidebarCommand}">
                        <FontIcon Glyph="&#xE700;" FontSize="20" 
                                 Foreground="{StaticResource TextTertiaryBrush}"/>
                    </Button>
                    
                    <!-- Title -->
                    <StackPanel Grid.Column="1" 
                               HorizontalAlignment="Center" 
                               VerticalAlignment="Center">
                        <TextBlock Text="{x:Bind ViewModel.GreetingText, Mode=OneWay}"
                                  FontSize="17" FontWeight="SemiBold"
                                  Foreground="{StaticResource TextPrimaryBrush}"
                                  HorizontalAlignment="Center"/>
                        <StackPanel Orientation="Horizontal" 
                                   HorizontalAlignment="Center" 
                                   Spacing="6" Margin="0,2,0,0">
                            <Ellipse Width="6" Height="6" 
                                    Fill="{StaticResource AccentIndigoBrush}"/>
                            <TextBlock Text="Vira AI" FontSize="11"
                                      Foreground="{StaticResource TextMutedBrush}"
                                      CharacterSpacing="30"/>
                        </StackPanel>
                    

### 6. Main Chat Screen Layout

The MainChatView displays the conversation with header, scrollable messages, and floating input area.

**Key Layout Elements:**

1. **Header Bar**: Semi-transparent with backdrop blur, contains menu button, greeting text, and settings button
2. **Message ScrollViewer**: Scrollable area with messages, auto-scrolls to bottom on new messages
3. **Floating Input Area**: Fixed at bottom with gradient background, contains quick actions and input controls

**Layout Hierarchy:**
- Grid (root)
  - AmbientBackground (custom control with gradient circles)
  - Grid (main content)
    - Border (header with acrylic backdrop)
    - ScrollViewer (messages)
    - Grid (floating input area)

**Message List Implementation:**

Messages are displayed in an ItemsControl with ItemsStackPanel for virtualization:

```xml
<ScrollViewer Grid.Row="1" Padding="16,20,16,200">
    <ItemsControl ItemsSource="{x:Bind ViewModel.Messages, Mode=OneWay}">
        <ItemsControl.ItemTemplate>
            <DataTemplate x:DataType="models:Message">
                <controls:MessageBubble MessageRole="{x:Bind Role}"
                                       MessageContent="{x:Bind Content}"
                                       Timestamp="{x:Bind FormattedTime}"
                                       Margin="0,0,0,16"/>
            </DataTemplate>
        </ItemsControl.ItemTemplate>
    </ItemsControl>
</ScrollViewer>
```


### 7. Voice Active Screen

The VoiceActiveView provides full-screen voice interaction with animated orb and waveform visualizer.

**Key Components:**

1. **Animated Background**: Dark background (#101f22) with pulsing gradient overlays
2. **Voice Orb**: Circular animated element with rings, glow, and "V" logo
3. **Waveform Visualizer**: 40 animated bars showing audio levels
4. **Transcript Display**: Real-time text display of spoken words
5. **Status Indicator**: Colored dot with label (LISTENING, PROCESSING, DONE)
6. **Action Buttons**: Close, Send to Vira, Cancel/Retry

**Voice Orb Structure:**

The Voice Orb consists of multiple layered elements:
- Outer glow (radial gradient with blur)
- Outer ring 1 (272px diameter, animated scale and opacity)
- Outer ring 2 (292px diameter, animated scale and opacity)
- Main orb container (192px diameter, gradient background)
- Inner orb (128px diameter, rotating gradient)
- "V" logo (centered, gradient text effect)

**Animation States:**

- **Idle**: Static orb, minimal waveform
- **Listening**: Pulsing orb, active red waveform
- **Processing**: Pulsing orb with logo fade, active purple waveform
- **Done**: Static orb, minimal waveform, show send button


### 8. Waveform Visualizer Component

The WaveformVisualizer displays 40 animated vertical bars representing audio levels.

**Implementation Approach:**

```csharp
public sealed partial class WaveformVisualizer : UserControl
{
    private const int BarCount = 40;
    private Rectangle[] bars;
    private DispatcherTimer animationTimer;
    private Random random = new Random();
    
    public VoiceState State { get; set; } = VoiceState.Idle;
    
    public WaveformVisualizer()
    {
        this.InitializeComponent();
        InitializeBars();
        InitializeAnimation();
    }
    
    private void InitializeBars()
    {
        bars = new Rectangle[BarCount];
        var container = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3 };
        
        for (int i = 0; i < BarCount; i++)
        {
            var bar = new Rectangle
            {
                Width = 4,
                Height = GetBellCurveHeight(i, 4), // Initial height
                RadiusX = 2,
                RadiusY = 2,
                Fill = GetBarColor(State)
            };
            bars[i] = bar;
            container.Children.Add(bar);
        }
        
        RootGrid.Children.Add(container);
    }
    
    private void InitializeAnimation()
    {
        animationTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        animationTimer.Tick += AnimateBars;
    }
    
    private void AnimateBars(object sender, object e)
    {
        if (State == VoiceState.Idle) return;
        
        for (int i = 0; i < BarCount; i++)
        {
            double baseHeight = State == VoiceState.Processing ? 40 : 25;
            double noise = random.NextDouble() * baseHeight * 0.5;
            double signal = baseHeight * 0.5 + noise;
            double bellCurve = GetBellCurveMultiplier(i);
            double targetHeight = Math.Max(4, signal * bellCurve);
            
            AnimateBarHeight(bars[i], targetHeight);
        }
    }
    
    private double GetBellCurveMultiplier(int index)
    {
        double center = BarCount / 2.0;
        double distance = Math.Abs(index - center);
        double maxDistance = BarCount / 2.0;
        return 1 - Math.Pow(distance / maxDistance, 2); // Quadratic falloff
    }
    
    private void AnimateBarHeight(Rectangle bar, double targetHeight)
    {
        var animation = new DoubleAnimation
        {
            To = targetHeight,
            Duration = TimeSpan.FromMilliseconds(50),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        
        Storyboard.SetTarget(animation, bar);
        Storyboard.SetTargetProperty(animation, "Height");
        
        var storyboard = new Storyboard();
        storyboard.Children.Add(animation);
        storyboard.Begin();
    }
    
    public void Start()
    {
        animationTimer.Start();
        UpdateBarColors();
    }
    
    public void Stop()
    {
        animationTimer.Stop();
        ResetBars();
    }
    
    private void UpdateBarColors()
    {
        var color = GetBarColor(State);
        foreach (var bar in bars)
        {
            bar.Fill = new SolidColorBrush(color);
        }
    }
    
    private Color GetBarColor(VoiceState state)
    {
        return state switch
        {
            VoiceState.Listening => Color.FromArgb(0xFF, 0xEF, 0x44, 0x44), // Red
            VoiceState.Processing => Color.FromArgb(0xFF, 0xA8, 0x55, 0xF7), // Purple
            _ => Color.FromArgb(0xFF, 0xE5, 0xE7, 0xEB) // Gray
        };
    }
}

public enum VoiceState
{
    Idle,
    Listening,
    Processing,
    Done
}
```


## Data Models

### Message Model

```csharp
public class Message : INotifyPropertyChanged
{
    public int Id { get; set; }
    public MessageRole Role { get; set; }
    public string Text { get; set; }
    public MessageType Type { get; set; }
    public DateTime Timestamp { get; set; }
    
    // Optional data for specialized message types
    public WeatherData WeatherData { get; set; }
    public List<NewsItem> NewsItems { get; set; }
    public List<ScheduleItem> ScheduleItems { get; set; }
    public List<TrafficRoute> TrafficRoutes { get; set; }
    
    public string FormattedTime => Timestamp.ToString("hh:mm tt");
    
    public object Content
    {
        get
        {
            return Type switch
            {
                MessageType.Weather => new WeatherCard { Data = WeatherData },
                MessageType.News => new NewsCard { Items = NewsItems },
                MessageType.Schedule => new ScheduleCard { Items = ScheduleItems, Title = Text },
                MessageType.Traffic => new TrafficCard { Routes = TrafficRoutes, Title = Text },
                _ => new TextBlock { Text = Text, Style = (Style)Application.Current.Resources["MessageTextStyle"] }
            };
        }
    }
    
    public event PropertyChangedEventHandler PropertyChanged;
}

public enum MessageType
{
    Text,
    Weather,
    News,
    Schedule,
    Traffic,
    Reminder
}
```

### Weather Data Model

```csharp
public class WeatherData
{
    public string City { get; set; }
    public string Temperature { get; set; }
    public string Condition { get; set; }
    public string Humidity { get; set; }
    public string UVIndex { get; set; }
    public string TomorrowForecast { get; set; }
}
```

### News Item Model

```csharp
public class NewsItem
{
    public string Category { get; set; }
    public string Title { get; set; }
    public string Source { get; set; }
    public string Time { get; set; }
    public string ThumbnailUrl { get; set; }
}
```

### Schedule Item Model

```csharp
public class ScheduleItem
{
    public string Time { get; set; }
    public string Title { get; set; }
    public string Location { get; set; }
    public string Color { get; set; }
    public string Duration { get; set; }
    public List<string> Participants { get; set; }
}
```

### Traffic Route Model

```csharp
public class TrafficRoute
{
    public string RouteName { get; set; }
    public string ETA { get; set; }
    public string Status { get; set; }
    public string StatusColor { get; set; }
}
```

### Quick Action Model

```csharp
public class QuickAction
{
    public string Label { get; set; }
    public string IconGlyph { get; set; }
    public string IconColor { get; set; }
    public string Query { get; set; }
}
```


## Correctness Properties

A property is a characteristic or behavior that should hold true across all valid executions of a system—essentially, a formal statement about what the system should do. Properties serve as the bridge between human-readable specifications and machine-verifiable correctness guarantees.

### Property 1: Message Bubble Role-Based Styling

*For any* message with a specified role (User or AI), the rendered message bubble should have styling that matches the role: User messages should have purple background (#8b5cf6), right alignment, and corner radius (16,16,16,2), while AI messages should have semi-transparent white background (5% opacity), left alignment, border (8% white opacity), and corner radius (16,16,2,16).

**Validates: Requirements 4.1, 4.2, 4.3, 4.4, 4.5, 4.6**

### Property 2: Message Bubble Animation

*For any* message bubble that is added to the visual tree, the bubble should animate in with fade (opacity 0→1), slide-up (translateY 12→0), and scale (0.96→1) effects over 280ms duration.

**Validates: Requirements 4.10**

### Property 3: Quick Action Button Rendering

*For any* quick action button in the quick action bar, the button should have semi-transparent white background (5% opacity), white border (10% opacity), rounded corners (16px), proper spacing (8px between buttons), and display an icon with role-specific color alongside label text.

**Validates: Requirements 5.3, 5.4, 5.7, 5.8, 5.9, 5.10**

### Property 4: Quick Action Button Interaction

*For any* quick action button that is tapped, the button should scale to 93% size with spring animation and send the associated query to the chat.

**Validates: Requirements 5.5, 5.6**

### Property 5: Voice State Visual Feedback

*For any* voice state (Listening, Processing, Done), the Voice Active Screen should display the correct status indicator color (cyan for Listening, purple for Processing, green for Done) and animation behavior (pulsing for Listening/Processing, static for Done).

**Validates: Requirements 7.8, 7.9, 7.10**

### Property 6: Voice Orb Animation States

*For any* voice state that is "listening" or "processing", the Voice Orb should animate with scale pulsing (1.0→1.04→1.0) over 2 seconds repeating, and outer rings should scale and fade with animation.

**Validates: Requirements 8.4, 8.5, 8.6**

### Property 7: Waveform Bar Count and Distribution

*For any* waveform visualizer instance, the visualizer should display exactly 40 vertical bars with 3px spacing, and bar heights should follow a bell curve distribution where center bars are taller than edge bars.

**Validates: Requirements 9.1, 9.2**

### Property 8: Waveform State-Based Coloring

*For any* voice state, the waveform bars should be colored according to the state: red (#ef4444) for Listening, purple (#a855f7) for Processing, gray (#e5e7eb) for Idle.

**Validates: Requirements 9.4, 9.6, 9.8**

### Property 9: Card Component Type Rendering

*For any* message with specialized data (weather, news, schedule, traffic), the system should render the appropriate card component (WeatherCard, NewsCard, ScheduleCard, TrafficCard) with the provided data.

**Validates: Requirements 10.1, 10.4, 10.7, 10.10**

### Property 10: Card Component Styling Consistency

*For any* card component, the card should use 15px font size for primary text, 13px for secondary text, 12px padding, and 12px spacing between items.

**Validates: Requirements 10.13, 10.14**

### Property 11: Loading Indicator Display

*For any* AI processing state, the system should display a loading indicator positioned on the left side with sparkle icon, "Vira is thinking..." text, and 4 animated bars with staggered height/opacity animations.

**Validates: Requirements 11.1, 11.2, 11.3, 11.4, 11.5, 11.6**

### Property 12: Chat History Sidebar Interaction

*For any* sidebar open action, the Chat History Sidebar should slide in from the left with animation, display header with title and close button, show grouped conversation list, and close when close button or backdrop is tapped.

**Validates: Requirements 12.1, 12.2, 12.3, 12.4, 12.10**

### Property 13: Permission Dialog Display

*For any* permission request, the system should display a Permission Dialog with semi-transparent dark background, icon, title, description, and two buttons ("Cancel" and "Grant Permission").

**Validates: Requirements 13.1, 13.2, 13.3, 13.4, 13.5, 13.6**

### Property 14: Error Snackbar Behavior

*For any* error or success event, the system should display an Error Snackbar at the bottom with appropriate styling (red accent for errors, green for success), title and description, icon, and auto-dismiss after 4 seconds.

**Validates: Requirements 14.1, 14.2, 14.3, 14.4, 14.5, 14.6**

### Property 15: Button Press Animation

*For any* button that is tapped, the button should scale to 90-95% size with spring animation during the press.

**Validates: Requirements 16.3**

### Property 16: Screen Transition Animation

*For any* screen navigation, the new screen should fade in with 300ms duration.

**Validates: Requirements 16.4**

### Property 17: Responsive Message Bubble Width

*For any* screen width, message bubbles should have maximum width of 85% of screen width to prevent overly wide text.

**Validates: Requirements 17.3**

### Property 18: Touch Target Minimum Size

*For any* interactive element (button, tap target), the element should have minimum touch target size of 44×44 pixels.

**Validates: Requirements 18.1**

### Property 19: Text Contrast Ratio

*For any* text element, the text should have minimum contrast ratio of 4.5:1 against its background (WCAG AA compliance).

**Validates: Requirements 18.3**

### Property 20: Animation Frame Rate

*For any* animation, the animation should maintain 60 FPS performance on target Android devices (Snapdragon 600 series or equivalent).

**Validates: Requirements 16.8, 19.4**


## Error Handling

### UI Rendering Errors

**Error Type**: Resource not found (color, brush, style)
**Handling**: Provide fallback values in code-behind. Log warning with resource key. Display error snackbar to user if critical resource is missing.

**Error Type**: XAML parsing error
**Handling**: Catch XamlParseException during page load. Display error dialog with details. Fall back to minimal UI if possible.

### Animation Errors

**Error Type**: Composition API not available
**Handling**: Fall back to XAML Storyboard animations. Reduce animation complexity if performance is poor.

**Error Type**: Animation performance degradation
**Handling**: Monitor frame rate. Disable non-essential animations if FPS drops below 30. Log performance metrics.

### Data Binding Errors

**Error Type**: Null reference in binding
**Handling**: Use x:Bind with FallbackValue. Provide default values in ViewModel properties. Log binding errors in debug mode.

**Error Type**: Type conversion error
**Handling**: Implement IValueConverter with try-catch. Return fallback value on conversion failure.

### Navigation Errors

**Error Type**: Navigation to non-existent page
**Handling**: Catch NavigationFailedException. Display error snackbar. Navigate to home screen as fallback.

**Error Type**: Back navigation when stack is empty
**Handling**: Check CanGoBack before calling GoBack(). Exit app if on root page.

### Voice Interaction Errors

**Error Type**: Microphone permission denied
**Handling**: Display Permission Dialog explaining why permission is needed. Disable voice button if permanently denied.

**Error Type**: Speech recognition failure
**Handling**: Display error snackbar with retry option. Fall back to text input.

**Error Type**: Voice state transition error
**Handling**: Reset voice state to Idle. Stop all animations. Log error details.

### Card Rendering Errors

**Error Type**: Missing or invalid card data
**Handling**: Display placeholder card with error message. Log data validation error.

**Error Type**: Image loading failure (news thumbnails)
**Handling**: Display fallback icon. Continue rendering rest of card.

### Performance Degradation

**Error Type**: Memory usage exceeds 150MB
**Handling**: Clear message history beyond last 100 messages. Trigger garbage collection. Log memory warning.

**Error Type**: UI thread blocking
**Handling**: Move heavy operations to background thread. Display loading indicator. Timeout after 5 seconds.


## Testing Strategy

### Dual Testing Approach

The testing strategy employs both unit testing and property-based testing to ensure comprehensive coverage:

- **Unit tests**: Verify specific examples, edge cases, and error conditions
- **Property tests**: Verify universal properties across all inputs

Both approaches are complementary and necessary. Unit tests catch concrete bugs in specific scenarios, while property tests verify general correctness across a wide range of inputs.

### Unit Testing

Unit tests will focus on:

1. **Specific Examples**: Concrete test cases demonstrating correct behavior
   - Message bubble renders correctly for user message
   - Message bubble renders correctly for AI message
   - Quick action button sends correct query
   - Voice state transitions correctly

2. **Edge Cases**: Boundary conditions and special cases
   - Empty message text
   - Very long message text (>1000 characters)
   - Rapid button taps
   - Screen rotation during animation

3. **Error Conditions**: Error handling and recovery
   - Missing resource dictionary entries
   - Null data in card components
   - Navigation failures
   - Permission denial

4. **Integration Points**: Component interactions
   - ViewModel to View data binding
   - Navigation between screens
   - Service integration (existing VIRA services)

**Unit Test Framework**: MSTest or NUnit
**Mocking**: Moq for service dependencies
**UI Testing**: Uno.UITest for Android UI automation

### Property-Based Testing

Property tests will verify universal properties across randomized inputs:

1. **UI Rendering Properties**: Visual correctness across variations
   - Message bubbles with random roles, text, timestamps
   - Card components with random data
   - Quick action buttons with random configurations

2. **Animation Properties**: Animation behavior across states
   - Button press animations with random button types
   - Voice orb animations with random state transitions
   - Waveform animations with random audio levels

3. **Layout Properties**: Responsive behavior across screen sizes
   - Message bubble width at random screen widths (360-480px)
   - Input area layout at random screen widths
   - Card component layout with random content lengths

4. **Interaction Properties**: User interaction correctness
   - Button taps trigger correct actions
   - Scroll behavior with random message counts
   - Navigation with random navigation paths

**Property Test Framework**: FsCheck (F# property testing library usable from C#)
**Configuration**: Minimum 100 iterations per property test
**Tagging**: Each test tagged with feature name and property number

**Example Property Test Tag Format**:
```csharp
[TestMethod]
[TestCategory("Feature: vira-ui-redesign, Property 1: Message Bubble Role-Based Styling")]
public void MessageBubble_RoleBasedStyling_Property()
{
    // Property test implementation
}
```

### Test Coverage Goals

- **Unit Test Coverage**: 80% code coverage for ViewModels and custom controls
- **Property Test Coverage**: All 20 correctness properties implemented as property tests
- **UI Test Coverage**: Critical user flows (send message, voice interaction, navigation)
- **Performance Test Coverage**: All performance requirements (render time, FPS, memory)

### Testing Tools

- **Unit Testing**: MSTest / NUnit
- **Property Testing**: FsCheck
- **UI Testing**: Uno.UITest
- **Performance Testing**: Visual Studio Profiler, Android Profiler
- **Accessibility Testing**: Accessibility Insights for Android
- **Visual Regression**: Percy or Applitools (optional)

### Continuous Integration

All tests will run on CI pipeline:
- Unit tests: Run on every commit
- Property tests: Run on every commit (with reduced iteration count for speed)
- UI tests: Run on pull requests
- Performance tests: Run nightly on target devices

