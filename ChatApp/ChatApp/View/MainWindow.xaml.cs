using System;
using System.ComponentModel;
using System.Media;
using System.Threading.Tasks;
using System.Windows;
using ChatApp.ViewModel;

namespace ChatApp.View
{
    /// Interaction logic for MainWindow.xaml
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();

            if (DataContext is MainViewModel vm)
            {
                vm.BuzzReceived += OnBuzzReceived;
            }
        }

        private async void Window_Closing(object? sender, CancelEventArgs e)
        {
            if (DataContext is MainViewModel vm)
            {
                try
                {
                    await vm.ShutdownAsync();
                }
                catch
                {
                    // Swallow exceptions to allow closing; errors are handled inside VM.
                }
            }
        }

        private async void OnBuzzReceived()
        {
            // Enkel "skaka fönster"-animation + systemljud.
            var originalLeft = Left;
            var originalTop = Top;
            var rand = new Random();

            try
            {
                for (int i = 0; i < 15; i++)
                {
                    Left = originalLeft + rand.Next(-5, 6);
                    Top = originalTop + rand.Next(-5, 6);
                    await Task.Delay(20);
                }
            }
            finally
            {
                Left = originalLeft;
                Top = originalTop;
            }

            SystemSounds.Beep.Play();
        }
    }
}
