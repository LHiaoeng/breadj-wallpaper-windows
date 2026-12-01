using Lively.Common;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Lively.UI.WinUI.UserControls
{
    public sealed partial class SponsorLinksControl : UserControl
    {
        public SponsorLinksControl()
        {
            this.InitializeComponent();
        }

        private void ChromaArtCard_Click(object sender, RoutedEventArgs e) =>
            LinkUtil.OpenBrowser(Constants.ApplicationType.SponsorChromaArtUrl);

        private void LLoveJCard_Click(object sender, RoutedEventArgs e) =>
            LinkUtil.OpenBrowser(Constants.ApplicationType.SponsorLLoveJUrl);
    }
}
