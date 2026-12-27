using System.ComponentModel;
using Windows.UI.Xaml.Media.Imaging;

namespace BedrockLauncher.Models
{
    public sealed class AddonItem : INotifyPropertyChanged
    {
        private BitmapImage _icon;

        public string Id { get; set; }
        public string Name { get; set; }
        public string Version { get; set; }
        public string TypeLabel { get; set; }
        public string FileName { get; set; }
        public string FileExtension { get; set; }
        public string Description { get; set; }
        public string FolderPath { get; set; }
        public string PackFilePath { get; set; }
        public string IconPath { get; set; }

        public BitmapImage Icon
        {
            get { return _icon; }
            set
            {
                _icon = value;
                OnPropertyChanged("Icon");
            }
        }

        public string Subtitle
        {
            get
            {
                return TypeLabel + "  ·  v" + Version + "  ·  " + FileName;
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged(string name)
        {
            var handler = PropertyChanged;
            if (handler != null)
            {
                handler(this, new PropertyChangedEventArgs(name));
            }
        }
    }
}
