using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Grid.AddinManager.UI
{
    public partial class MainWindow : Window
    {
        readonly MainViewModel _vm;

        /// <summary>Last row clicked: Shift+click checks everything between it and the new one.</summary>
        AddinRow _anchor;

        public MainWindow(MainViewModel viewModel)
        {
            InitializeComponent();
            _vm = viewModel;
            DataContext = viewModel;
            PreviewKeyDown += OnPreviewKeyDown;
            Closing += OnClosing;
        }

        /// <summary>The search box of the page shown.</summary>
        TextBox ActiveSearch => _vm.ShowTools ? ToolSearch : Search;

        void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                ActiveSearch.Focus();
                ActiveSearch.SelectAll();
                e.Handled = true;
            }
            else if ((e.Key == Key.D1 || e.Key == Key.D2) && Keyboard.Modifiers == ModifierKeys.Control)
            {
                _vm.ShowTools = e.Key == Key.D2;
                e.Handled = true;
            }
            else if (e.Key == Key.F5)
            {
                _vm.Refresh.Execute(null);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                TextBox search = ActiveSearch;
                if (search.IsKeyboardFocused && search.Text.Length > 0)
                    search.Clear();
                else if (_vm.ShowTools && Keyboard.FocusedElement is TextBox box && !box.IsReadOnly && box != search)
                    ToolList.Focus(); // leaving a note box: Escape never closes the window while typing
                else
                    Close();
                e.Handled = true;
            }
        }

        /// <summary>Pending changes are never lost silently; notes typed a moment ago are written.</summary>
        void OnClosing(object sender, CancelEventArgs e)
        {
            _vm.Tools.SaveNotes();
            int pending = _vm.PendingCount;
            if (pending == 0)
                return;
            MessageBoxResult answer = MessageBox.Show(this,
                "Apply the " + pending + (pending == 1 ? " pending change" : " pending changes") + " before closing?",
                "Add-in Manager", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (answer == MessageBoxResult.Cancel)
                e.Cancel = true;
            else if (answer == MessageBoxResult.Yes)
            {
                _vm.Apply.Execute(null);
                // Something was skipped: stay open so the reasons can be read.
                if (_vm.PendingCount > 0)
                    e.Cancel = true;
            }
        }

        /// <summary>The window has no system title bar: dragging the header moves it.</summary>
        void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }

        void Close_Click(object sender, RoutedEventArgs e) => Close();

        void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        void ClearSearch_Click(object sender, RoutedEventArgs e)
        {
            Search.Clear();
            Search.Focus();
        }

        /// <summary>
        /// A click anywhere on a row (not on its check box or switch, which handle their own clicks) checks or unchecks it.
        /// </summary>
        void Row_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (!(((FrameworkElement)sender).DataContext is AddinRow row))
                return;
            bool value = !row.IsChecked;
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0 && _anchor != null && _anchor != row)
                _vm.CheckRange(_anchor, row, value);
            else
                row.IsChecked = value;
            _anchor = row;
            e.Handled = true;
        }

        void RowCheck_Click(object sender, RoutedEventArgs e)
        {
            if (!(((FrameworkElement)sender).DataContext is AddinRow row))
                return;
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0 && _anchor != null && _anchor != row)
                _vm.CheckRange(_anchor, row, row.IsChecked);
            _anchor = row;
        }

        static AddinRow RowOf(object menuItem) => (menuItem as FrameworkElement)?.DataContext as AddinRow;

        void OpenFolder_Click(object sender, RoutedEventArgs e)
        {
            AddinRow row = RowOf(sender);
            if (row != null)
                Start("explorer.exe", "/select,\"" + row.Entry.ManifestPath + "\"");
        }

        void OpenManifest_Click(object sender, RoutedEventArgs e)
        {
            AddinRow row = RowOf(sender);
            if (row != null)
                Start("notepad.exe", "\"" + row.Entry.ManifestPath + "\"");
        }

        void CopyPath_Click(object sender, RoutedEventArgs e)
        {
            AddinRow row = RowOf(sender);
            if (row == null)
                return;
            try
            {
                Clipboard.SetText(row.Entry.ManifestPath);
                _vm.Status = "Path copied: " + row.Entry.ManifestPath;
            }
            catch (Exception ex)
            {
                _vm.Status = "Could not copy the path: " + ex.Message;
            }
        }

        void CheckSameName_Click(object sender, RoutedEventArgs e)
        {
            AddinRow row = RowOf(sender);
            if (row == null)
                return;
            row.IsChecked = true;
            _vm.CheckSameName.Execute(null);
        }

        void DeleteProfile_Click(object sender, RoutedEventArgs e)
        {
            var profile = _vm.SelectedProfile;
            if (profile == null)
                return;
            if (MessageBox.Show(this, "Delete the profile \"" + profile.Name + "\"?", "Add-in Manager",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                _vm.DeleteSelectedProfile();
        }

        // ---------------------------------------------------------------- Tools page

        void PageAddins_Click(object sender, RoutedEventArgs e) => _vm.ShowTools = false;

        void PageTools_Click(object sender, RoutedEventArgs e) => _vm.ShowTools = true;

        void ClearToolSearch_Click(object sender, RoutedEventArgs e)
        {
            ToolSearch.Clear();
            ToolSearch.Focus();
        }

        /// <summary>The tool a menu item or button belongs to: its row, else the selected tool.</summary>
        ToolRow ToolOf(object sender) => (sender as FrameworkElement)?.DataContext as ToolRow ?? _vm.Tools.Selected;

        void OpenToolFolder_Click(object sender, RoutedEventArgs e)
        {
            ToolRow tool = ToolOf(sender);
            if (tool?.Folder == null)
                return;
            if (tool.BundleFolder == null && tool.Assembly != null && System.IO.File.Exists(tool.Assembly))
                Start("explorer.exe", "/select,\"" + tool.Assembly + "\"");
            else
                Start("explorer.exe", "\"" + tool.Folder + "\"");
        }

        void CopyToolName_Click(object sender, RoutedEventArgs e)
        {
            ToolRow tool = ToolOf(sender);
            if (tool == null)
                return;
            try
            {
                Clipboard.SetText(tool.Name);
                _vm.Status = "Copied: " + tool.Name;
            }
            catch (Exception ex)
            {
                _vm.Status = "Could not copy the name: " + ex.Message;
            }
        }

        void ShowToolAddin_Click(object sender, RoutedEventArgs e)
        {
            ToolRow tool = ToolOf(sender);
            if (tool != null)
                _vm.ShowAddinsOf.Execute(tool);
        }

        void Start(string exe, string arguments)
        {
            try
            {
                Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                _vm.Status = "Could not open it: " + ex.Message;
            }
        }
    }
}
