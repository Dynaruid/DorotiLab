using System.ComponentModel;

namespace DorotiCarouselApp.ViewModels;

internal abstract class ViewModel : INotifyPropertyChanged
{
    private static readonly PropertyChangedEventArgs AllProperties = new(null);

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void NotifyChanged() => PropertyChanged?.Invoke(this, AllProperties);
}
