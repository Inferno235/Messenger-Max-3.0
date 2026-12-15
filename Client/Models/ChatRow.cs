using System.Windows.Media.Imaging;
using Shared;

namespace Client.Models;

public record ChatRow(ChatMessage Item, bool Mine, BitmapImage? Preview, bool SystemEvent = false)
{
    public string Time => Item.SentAt.ToLocalTime().ToString("dd.MM.yyyy  HH:mm:ss");
    public string Author => Mine ? Item.Author + " · вы" : Item.Author;
    public string Caption => Item.Image != null && Preview == null
        ? Item.Text + " [Не удалось показать изображение]" : Item.Text;
    public bool HasText => Caption.Length > 0;
    public bool HasPicture => Preview != null;
}
