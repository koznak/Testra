using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Testra.App.WinUI.Services;
using Testra.App.WinUI.ViewModels;
using Testra.Application.DTOs;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.System;
using WinRT.Interop;

namespace Testra.App.WinUI;

public sealed partial class MainWindow : Window
{
    private bool _sidebarDragging;
    private bool _responseDragging;
    private ColumnDefinition? _sidebarColumn;
    private RowDefinition? _responseRow;

    public MainWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        ViewModel = App.Services.GetRequiredService<MainViewModel>();
        RootGrid.DataContext = ViewModel;

        if (App.Services.GetService<IUiDispatcher>() is UiDispatcher dispatcher)
        {
            dispatcher.Attach(DispatcherQueue);
        }

        Activated += async (_, _) =>
        {
            if (ViewModel.WorkspaceId == Guid.Empty)
            {
                await ViewModel.InitializeAsync();
            }
        };

        RootGrid.Loaded += (_, _) =>
        {
            _sidebarColumn = ((Grid)RootGrid.Children[1]).ColumnDefinitions[0];
            _responseRow = ResponseRowDef;
            SetupKeyboardAccelerators();
        };
    }

    public MainViewModel ViewModel { get; }

    private void SetupKeyboardAccelerators()
    {
        RootGrid.KeyboardAccelerators.Add(CreateAccelerator(VirtualKeyModifiers.Control, VirtualKey.Enter, async () =>
        {
            await ViewModel.SendSelectedTabCommand.ExecuteAsync(null);
        }));
        RootGrid.KeyboardAccelerators.Add(CreateAccelerator(VirtualKeyModifiers.Control, VirtualKey.S, async () =>
        {
            await ViewModel.SaveSelectedTabCommand.ExecuteAsync(null);
        }));
        RootGrid.KeyboardAccelerators.Add(CreateAccelerator(VirtualKeyModifiers.Control, VirtualKey.N, () =>
        {
            ViewModel.OpenScratchTabCommand.Execute(null);
        }));
    }

    private static KeyboardAccelerator CreateAccelerator(
        VirtualKeyModifiers modifiers,
        VirtualKey key,
        Action action)
    {
        var accelerator = new KeyboardAccelerator { Modifiers = modifiers, Key = key };
        accelerator.Invoked += (_, args) =>
        {
            action();
            args.Handled = true;
        };
        return accelerator;
    }

    private static KeyboardAccelerator CreateAccelerator(
        VirtualKeyModifiers modifiers,
        VirtualKey key,
        Func<Task> action)
    {
        var accelerator = new KeyboardAccelerator { Modifiers = modifiers, Key = key };
        accelerator.Invoked += async (_, args) =>
        {
            await action();
            args.Handled = true;
        };
        return accelerator;
    }

    private async void Environment_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        await ViewModel.SelectedEnvironmentChangedCommand.ExecuteAsync(null);
    }

    private async void ManageEnvironments_Click(object sender, RoutedEventArgs e)
    {
        var vm = App.Services.GetRequiredService<EnvironmentManagerViewModel>();
        await vm.LoadAsync(ViewModel.WorkspaceId);

        var list = new ListView
        {
            ItemsSource = vm.Environments,
            DisplayMemberPath = "Name",
            Height = 120,
            Margin = new Thickness(0, 0, 0, 8)
        };
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedItem is EnvironmentDto env)
            {
                vm.SelectedEnvironment = env;
            }
        };

        var nameBox = new TextBox { Header = "Name", Margin = new Thickness(0, 0, 0, 8) };
        nameBox.SetBinding(TextBox.TextProperty, new Microsoft.UI.Xaml.Data.Binding
        {
            Source = vm,
            Path = new PropertyPath(nameof(EnvironmentManagerViewModel.EnvironmentName)),
            Mode = Microsoft.UI.Xaml.Data.BindingMode.TwoWay,
            UpdateSourceTrigger = Microsoft.UI.Xaml.Data.UpdateSourceTrigger.PropertyChanged
        });

        var vars = new ListView
        {
            ItemsSource = vm.Variables,
            Height = 180,
            ItemTemplate = CreateVariableTemplate()
        };

        var panel = new StackPanel { Spacing = 8, Width = 520 };
        panel.Children.Add(list);
        panel.Children.Add(nameBox);
        panel.Children.Add(vars);

        var dialog = new ContentDialog
        {
            Title = "Environments",
            Content = panel,
            PrimaryButtonText = "Save",
            SecondaryButtonText = "Add",
            CloseButtonText = "Close",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = Content.XamlRoot
        };

        dialog.PrimaryButtonClick += async (_, args) =>
        {
            args.Cancel = true;
            await vm.SaveCommand.ExecuteAsync(null);
            await ViewModel.RefreshEnvironmentsCommand.ExecuteAsync(null);
        };
        dialog.SecondaryButtonClick += async (_, args) =>
        {
            args.Cancel = true;
            await vm.CreateCommand.ExecuteAsync(null);
            list.ItemsSource = null;
            list.ItemsSource = vm.Environments;
        };

        await dialog.ShowAsync();
        await ViewModel.RefreshEnvironmentsCommand.ExecuteAsync(null);
    }

    private static DataTemplate CreateVariableTemplate()
    {
        // Simple code-built template is awkward in WinUI; use ItemTemplate selector fallback via ItemClick UI.
        // For dialog simplicity, variables are edited via a compact ItemsControl-like ListView with ToString.
        if (Microsoft.UI.Xaml.Application.Current.Resources.TryGetValue("VariableRowTemplate", out var template)
            && template is DataTemplate dataTemplate)
        {
            return dataTemplate;
        }

        return CreateFallbackVariableTemplate();
    }

    private static DataTemplate CreateFallbackVariableTemplate()
    {
        var xaml = """
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
              <Grid ColumnSpacing="8">
                <Grid.ColumnDefinitions>
                  <ColumnDefinition Width="Auto"/>
                  <ColumnDefinition Width="140"/>
                  <ColumnDefinition Width="*"/>
                  <ColumnDefinition Width="Auto"/>
                </Grid.ColumnDefinitions>
                <CheckBox IsChecked="{Binding IsEnabled, Mode=TwoWay}"/>
                <TextBox Grid.Column="1" Text="{Binding Key, Mode=TwoWay, UpdateSourceTrigger=PropertyChanged}" PlaceholderText="Key"/>
                <TextBox Grid.Column="2" Text="{Binding Value, Mode=TwoWay, UpdateSourceTrigger=PropertyChanged}" PlaceholderText="Value"/>
                <CheckBox Grid.Column="3" Content="Secret" IsChecked="{Binding IsSecret, Mode=TwoWay}"/>
              </Grid>
            </DataTemplate>
            """;
        return (DataTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load(xaml);
    }

    private void ToggleHistory_Click(object sender, RoutedEventArgs e) =>
        ViewModel.IsHistoryOpen = !ViewModel.IsHistoryOpen;

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker();
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
        picker.FileTypeFilter.Add(".json");
        picker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
        var file = await picker.PickSingleFileAsync();
        if (file is null)
        {
            return;
        }

        var json = await FileIO.ReadTextAsync(file);
        await ViewModel.ImportCollectionCommand.ExecuteAsync(json);
    }

    private async void Settings_Click(object sender, RoutedEventArgs e)
    {
        var vm = App.Services.GetRequiredService<SettingsViewModel>();
        await vm.LoadAsync();

        var panel = new StackPanel { Spacing = 12, Width = 360 };
        var timeout = new NumberBox
        {
            Header = "Request timeout (seconds)",
            Value = vm.RequestTimeoutSeconds,
            Minimum = 1,
            Maximum = 600
        };
        var ssl = new ToggleSwitch { Header = "Validate SSL certificates", IsOn = vm.ValidateSsl };
        var redirects = new ToggleSwitch { Header = "Follow redirects", IsOn = vm.FollowRedirects };
        var maxBody = new NumberBox
        {
            Header = "Max response body (bytes)",
            Value = vm.MaxResponseBodyBytes,
            Minimum = 1024,
            Maximum = 104857600
        };
        panel.Children.Add(timeout);
        panel.Children.Add(ssl);
        panel.Children.Add(redirects);
        panel.Children.Add(maxBody);

        var dialog = new ContentDialog
        {
            Title = "Settings",
            Content = panel,
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            XamlRoot = Content.XamlRoot
        };

        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary)
        {
            vm.RequestTimeoutSeconds = (int)timeout.Value;
            vm.ValidateSsl = ssl.IsOn;
            vm.FollowRedirects = redirects.IsOn;
            vm.MaxResponseBodyBytes = (long)maxBody.Value;
            await vm.SaveCommand.ExecuteAsync(null);
            ViewModel.StatusMessage = vm.Message ?? "Settings saved";
        }
    }

    private async void NewCollection_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.CreateCollectionCommand.ExecuteAsync(null);

    private async void NewRequest_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.CreateRequestCommand.ExecuteAsync(ViewModel.SelectedNode);

    private void NewScratchTab_Click(object sender, RoutedEventArgs e) =>
        ViewModel.OpenScratchTabCommand.Execute(null);

    private void CloseTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: RequestTabViewModel tab })
        {
            ViewModel.CloseTabCommand.Execute(tab);
        }
    }

    private async void Send_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.SendSelectedTabCommand.ExecuteAsync(null);

    private void Stop_Click(object sender, RoutedEventArgs e) =>
        ViewModel.SelectedTab?.CancelSendCommand.Execute(null);

    private async void Save_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.SaveSelectedTabCommand.ExecuteAsync(null);

    private void CollectionsTree_ItemInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is TreeNodeViewModel node)
        {
            ViewModel.SelectedNode = node;
        }
    }

    private async void TreeNewFolder_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: TreeNodeViewModel node })
        {
            await ViewModel.CreateFolderCommand.ExecuteAsync(node);
        }
    }

    private async void TreeNewRequest_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: TreeNodeViewModel node })
        {
            await ViewModel.CreateRequestCommand.ExecuteAsync(node);
        }
    }

    private async void TreeExport_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: TreeNodeViewModel node })
        {
            return;
        }

        var collectionId = node.Kind == TreeNodeKind.Collection ? node.Id : node.CollectionId;
        if (collectionId is null)
        {
            return;
        }

        var json = await ViewModel.ExportCollectionJsonAsync(collectionId.Value);
        if (json is null)
        {
            return;
        }

        var picker = new FileSavePicker();
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
        picker.FileTypeChoices.Add("Postman Collection", [".json"]);
        picker.SuggestedFileName = $"{node.Name}.postman_collection";
        var file = await picker.PickSaveFileAsync();
        if (file is not null)
        {
            await FileIO.WriteTextAsync(file, json);
            ViewModel.StatusMessage = $"Exported to {file.Name}";
        }
    }

    private async void TreeRename_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: TreeNodeViewModel node })
        {
            return;
        }

        var box = new TextBox { Text = node.Name };
        var dialog = new ContentDialog
        {
            Title = "Rename",
            Content = box,
            PrimaryButtonText = "Rename",
            CloseButtonText = "Cancel",
            XamlRoot = Content.XamlRoot
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.RenameNodeCommand.ExecuteAsync((node, box.Text));
        }
    }

    private async void TreeDelete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: TreeNodeViewModel node })
        {
            await ViewModel.DeleteNodeCommand.ExecuteAsync(node);
        }
    }

    private async void History_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is HistoryItemDto item)
        {
            await ViewModel.ReopenHistoryCommand.ExecuteAsync(item);
        }
    }

    private async void ClearHistory_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.ClearHistoryCommand.ExecuteAsync(null);

    private void Splitter_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        _sidebarDragging = true;
        ((UIElement)sender).CapturePointer(e.Pointer);
    }

    private void Splitter_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_sidebarDragging || _sidebarColumn is null)
        {
            return;
        }

        var point = e.GetCurrentPoint(RootGrid).Position.X;
        _sidebarColumn.Width = new GridLength(Math.Clamp(point, 200, 480));
    }

    private void Splitter_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        _sidebarDragging = false;
        ((UIElement)sender).ReleasePointerCapture(e.Pointer);
    }

    private void ResponseSplitter_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        _responseDragging = true;
        ((UIElement)sender).CapturePointer(e.Pointer);
    }

    private void ResponseSplitter_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_responseDragging || _responseRow is null)
        {
            return;
        }

        var workspace = (Grid)RootGrid.Children[1];
        var editor = (Grid)workspace.Children[2];
        var y = e.GetCurrentPoint(editor).Position.Y;
        var height = editor.ActualHeight - y;
        _responseRow.Height = new GridLength(Math.Clamp(height, 120, Math.Max(160, editor.ActualHeight - 200)));
    }

    private void ResponseSplitter_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        _responseDragging = false;
        ((UIElement)sender).ReleasePointerCapture(e.Pointer);
    }
}
