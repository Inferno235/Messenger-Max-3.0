using Client.Models;
using Client.Services;
using Microsoft.Win32;
using Shared;
using System.Collections;
using System.Collections.ObjectModel;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Input;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace Client.Views;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<ChatRow> _rows = new();
    private ChatSession? _session;
    private ChatMessage? _editing;
    private byte[]? _attachment;
    private bool _ready;

    public MainWindow()
    {
        InitializeComponent();
        Feed.ItemsSource = _rows;
        Nickname.Focus();
    }

    private async void ToggleConnection(object sender, RoutedEventArgs e)
    {
        if (_session != null)
        {
            Disconnect();
            return;
        }

        string name = Nickname.Text.Trim();
        if (!IPAddress.TryParse(Address.Text.Trim(), out var address) ||
            address.AddressFamily != AddressFamily.InterNetwork ||
            !int.TryParse(Port.Text, out int port) || port is < 1 or > 65535 || name.Length == 0)
        {
            ShowError("Проверьте IPv4-адрес, порт от 1 до 65535 и имя.");
            return;
        }

        ShowError("");
        var session = new ChatSession();
        _session = session;
        Settings.IsEnabled = false;
        Status.Text = "Подключение…";
        Connect.Content = "Отключиться";
        try
        {
            await Task.Run(() => session.RunAsync(address, port, name, packet =>
            {
                var preview = Pictures.Preview(packet.Message?.Image);
                return Dispatcher.InvokeAsync(() =>
                {
                    if (_session == session)
                        Display(packet, preview);
                }).Task;
            }));
        }
        catch (Exception ex)
        {
            if (_session == session)
                ShowError(ex switch
                {
                    InvalidDataException => ex.Message,
                    OperationCanceledException => "Время подключения истекло.",
                    _ when session.Id == Guid.Empty => "Сервер недоступен. Проверьте адрес и порт.",
                    _ => "Соединение с сервером потеряно. Подключитесь снова."
                });
        }
        finally
        {
            if (_session == session)
                Disconnect();
        }
    }

    private void Disconnect()
    {
        var previous = _session;
        _session = null;
        previous?.Dispose();
        _ready = Composer.IsEnabled = false;
        Settings.IsEnabled = true;
        Connect.Content = "Подключиться";
        Status.Text = "Нет подключения";
        ResetDraft();
        SetUsers([]);
        for (int i = 0; i < _rows.Count; i++)
            if (_rows[i].Mine)
                _rows[i] = _rows[i] with { Mine = false };
    }

    private void Display(Packet packet, System.Windows.Media.Imaging.BitmapImage? preview)
    {
        switch (packet.Kind)
        {
            case Kind.Welcome:
                _rows.Clear();
                Hint.Visibility = Visibility.Collapsed;
                Status.Text = "Загрузка истории…";
                break;
            case Kind.Ready:
                _ready = Composer.IsEnabled = true;
                Status.Text = "В сети";
                Draft.Focus();
                ScrollToLast();
                break;
            case Kind.Users:
                SetUsers(packet.Names ?? []);
                break;
            case Kind.Error:
                ShowError(packet.Text);
                break;
            case Kind.Notice:
                var notice = new ChatMessage(0, Guid.Empty, packet.Text,
                    packet.Time ?? DateTimeOffset.Now, "");
                _rows.Add(new(notice, false, null, true));
                ScrollToLast();
                break;
            case Kind.Post:
            case Kind.Edit:
                var item = packet.Message!;
                var row = new ChatRow(item, item.Session == _session!.Id, preview);
                if (packet.Kind == Kind.Post)
                {
                    _rows.Add(row);
                    if (_ready)
                        ScrollToLast();
                }
                else if (Find(item.Id) is { } old)
                    _rows[_rows.IndexOf(old)] = row;
                break;
            case Kind.Delete:
                if (Find(packet.Id) is { } removed)
                    _rows.Remove(removed);
                if (_editing?.Id == packet.Id)
                    ResetDraft();
                break;
        }
    }

    private ChatRow? Find(long id) => _rows.FirstOrDefault(row => row.Item.Id == id && !row.SystemEvent);

    private void SetUsers(string[] names)
    {
        People.ItemsSource = names;
        Count.Text = $"В сети · {names.Length}";
    }

    private void ScrollToLast()
    {
        if (_rows.Count > 0)
            Feed.ScrollIntoView(_rows[^1]);
    }

    private void ShowError(string text)
    {
        Error.Text = text;
        Error.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private async Task SubmitAsync(Packet packet)
    {
        var current = _session;
        if (current == null || !_ready || !Composer.IsEnabled)
            return;

        Composer.IsEnabled = false;
        ShowError("");
        try
        {
            await current.SendAsync(packet);
            if (_session == current && packet.Kind != Kind.Delete)
                ResetDraft();
        }
        catch (Exception)
        {
            if (_session == current)
            {
                ShowError("Ошибка отправки. Соединение закрыто.");
                Disconnect();
            }
        }
        finally
        {
            if (_session == current)
            {
                Composer.IsEnabled = true;
                Draft.Focus();
            }
        }
    }

    private Task SendDraftAsync()
    {
        string text = Draft.Text.Trim();
        if (text.Length == 0 && _attachment == null && _editing?.Image == null)
            return Task.CompletedTask;
        return SubmitAsync(new(_editing == null ? Kind.Post : Kind.Edit,
            text, _editing?.Id ?? 0, _attachment));
    }

    private async void DraftKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;
        e.Handled = true;
        if (!e.IsRepeat)
            await SendDraftAsync();
    }

    private async void SendClick(object sender, RoutedEventArgs e) => await SendDraftAsync();

    private void Edit(object sender, RoutedEventArgs e)
    {
        if (!Composer.IsEnabled)
            return;
        _editing = ((ChatRow)((FrameworkElement)sender).DataContext).Item;
        _attachment = null;
        Draft.Text = _editing.Text;
        DraftLabel.Text = _editing.Image == null ? "Редактирование сообщения" : "Измените подпись или выберите другое фото";
        DraftInfo.Visibility = Visibility.Visible;
        Send.Content = "Сохранить";
        Draft.Focus();
        Draft.CaretIndex = Draft.Text.Length;
    }

    private async void Delete(object sender, RoutedEventArgs e)
    {
        var row = (ChatRow)((FrameworkElement)sender).DataContext;
        if (MessageBox.Show(this, "Удалить сообщение у всех?", "Общий чат",
            MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            await SubmitAsync(new(Kind.Delete, Id: row.Item.Id));
    }

    private void CancelDraft(object sender, RoutedEventArgs e) => ResetDraft();

    private void ResetDraft()
    {
        _editing = null;
        _attachment = null;
        Draft.Clear();
        DraftInfo.Visibility = Visibility.Collapsed;
        Send.Content = "Отправить";
    }

    private async void ChooseImage(object sender, RoutedEventArgs e)
    {
        var current = _session;
        var dialog = new OpenFileDialog { Filter = "Изображения|*.png;*.jpg;*.jpeg" };
        if (dialog.ShowDialog(this) != true || current != _session)
            return;
        Composer.IsEnabled = false;
        try
        {
            string path = dialog.FileName;
            var bytes = await Task.Run(() => Pictures.Read(path));
            if (current != _session)
                return;
            _attachment = bytes;
            DraftLabel.Text = (_editing == null ? "Фото — " : "Изменение — ") + Path.GetFileName(path);
            DraftInfo.Visibility = Visibility.Visible;
            Draft.Focus();
        }
        catch (Exception ex) { ShowError(ex.Message); }
        finally
        {
            if (current == _session)
            {
                Composer.IsEnabled = true;
                Draft.Focus();
            }
        }
    }

    private async void SaveImage(object sender, RoutedEventArgs e)
    {
        var row = (ChatRow)((FrameworkElement)sender).DataContext;
        var bytes = row.Item.Image!;
        var dialog = new SaveFileDialog
        {
            FileName = $"chat-{row.Item.Id}",
            Filter = Limits.IsPng(bytes) ? "PNG|*.png" : "JPEG|*.jpg;*.jpeg"
        };
        try
        {
            if (dialog.ShowDialog(this) == true)
                await File.WriteAllBytesAsync(dialog.FileName, bytes);
        }
        catch (Exception ex) { ShowError(ex.Message); }
    }

    private void WindowClosed(object? sender, EventArgs e) => _session?.Dispose();
}
