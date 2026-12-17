using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lively.Common;
using Lively.Common.Helpers;

namespace Lively.UI.Shared.ViewModels
{
    public partial class AboutViewModel : ObservableObject
    {
        public AboutViewModel(AppUpdateViewModel appUpdate)
        {
            AppUpdate = appUpdate;
        }

        public AppUpdateViewModel AppUpdate { get; }

        public string MainSiteUrl => EcosystemLinks.MainSiteDisplayUrl;

        public string WebsiteUrl => EcosystemLinks.WebsiteDisplayUrl;

        public string RepositoryUrl => Constants.ApplicationType.RepositoryUrl;

        public string IssuesUrl => Constants.ApplicationType.IssuesPageUrl;

        public string UpstreamRepositoryUrl => Constants.ApplicationType.UpstreamRepositoryUrl;

        public string LicenseUrl => Constants.ApplicationType.LicenseUrl;

        public string PrivacyPolicyUrl => Constants.ApplicationType.PrivacyPolicyUrl;

        [RelayCommand]
        private void OpenMainSite()
        {
            LinkUtil.OpenBrowser(EcosystemLinks.GetMainSiteUrl(EcosystemLinkPlacement.About));
        }

        [RelayCommand]
        private void OpenWebsite()
        {
            LinkUtil.OpenBrowser(EcosystemLinks.GetWebsiteUrl(EcosystemLinkPlacement.About));
        }

        [RelayCommand]
        private void OpenGithub()
        {
            LinkUtil.OpenBrowser(Constants.ApplicationType.RepositoryUrl);
        }

        [RelayCommand]
        private void OpenIssues()
        {
            LinkUtil.OpenBrowser(Constants.ApplicationType.IssuesPageUrl);
        }

        [RelayCommand]
        private void OpenUpstream()
        {
            LinkUtil.OpenBrowser(Constants.ApplicationType.UpstreamRepositoryUrl);
        }

        [RelayCommand]
        private void OpenLicense()
        {
            LinkUtil.OpenBrowser(Constants.ApplicationType.LicenseUrl);
        }

        [RelayCommand]
        private void OpenPrivacyPolicy()
        {
            LinkUtil.OpenBrowser(Constants.ApplicationType.PrivacyPolicyUrl);
        }
    }
}
