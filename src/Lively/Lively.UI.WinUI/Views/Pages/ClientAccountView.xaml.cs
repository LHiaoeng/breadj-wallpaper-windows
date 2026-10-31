using Lively.UI.Shared.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using System.ComponentModel;

namespace Lively.UI.WinUI.Views.Pages
{
    public sealed partial class ClientAccountView : Page
    {
        private readonly ClientAccountViewModel viewModel;

        public ClientAccountView()
        {
            InitializeComponent();
            viewModel = App.Services.GetRequiredService<ClientAccountViewModel>();
            DataContext = viewModel;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            if (e.Parameter is long wallpaperId)
                viewModel.SetPendingFavorite(wallpaperId);
            viewModel.PropertyChanged += ViewModel_PropertyChanged;
            _ = viewModel.RestoreAsync();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            viewModel.CancelPendingLogin();
            viewModel.NewPassword = string.Empty;
            viewModel.ConfirmPassword = string.Empty;
            viewModel.PropertyChanged -= ViewModel_PropertyChanged;
            base.OnNavigatedFrom(e);
        }

        private void NewPasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
        {
            viewModel.NewPassword = NewPasswordBox.Password;
        }

        private void ConfirmPasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
        {
            viewModel.ConfirmPassword = ConfirmPasswordBox.Password;
        }

        private void ViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ClientAccountViewModel.NewPassword) && string.IsNullOrEmpty(viewModel.NewPassword))
                NewPasswordBox.Password = string.Empty;
            if (e.PropertyName == nameof(ClientAccountViewModel.ConfirmPassword) && string.IsNullOrEmpty(viewModel.ConfirmPassword))
                ConfirmPasswordBox.Password = string.Empty;
        }
    }
}
