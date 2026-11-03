using Lively.Common;
using Lively.Common.Helpers.Files;
using Lively.Common.Services;
using Lively.Models;
using Lively.Models.Enums;
using System;
using System.Globalization;

namespace Lively.UI.Shared.ViewModels
{
    internal class LibraryAboutViewModel
    {
        public LibraryAboutViewModel(LibraryModel obj)
        {
            Title = obj.Title;
            Desc = obj.Desc;
            Author = obj.Author;
            SrcWebsite = LinkUtil.TrySanitizeUrl(obj.LivelyInfo.Contact, out Uri uri) ? uri : null;
            Type = obj.LivelyInfo.Type;
            Contact = obj.LivelyInfo.Contact;
            IsInstalled = !obj.LivelyInfo.IsAbsolutePath;

            try
            {
                DirectorySize = FileUtil.SizeSuffix(FileUtil.GetDirectorySize(obj.LivelyInfoFolderPath), 2);
            }
            catch (Exception ex)
            {
                DirectorySize = ex.Message;
            }
        }

        public LibraryAboutViewModel(OnlineWallpaperItem item, IResourceService resources)
        {
            Title = item.Title;
            Description = item.Description;
            TypeName = item.TypeName;
            SourceName = item.HasSource ? item.SourceName : null;
            SourceUrl = item.TitleLink;
            Copyright = item.Copyright;
            CopyrightLink = item.CopyrightLink;
            LaunchTime = item.LaunchTime;
            SetLinkAutomationNames(resources);
        }

        public LibraryAboutViewModel(LibraryModel obj, IResourceService resources)
        {
            Title = obj.Title;
            Description = obj.Desc;

            var association = LibraryViewModel.ReadOnlineWallpaperAssociation(obj.LivelyInfoFolderPath);
            TypeName = association?.CatalogType is 1 or 2
                ? OnlineWallpaperItem.GetTypeName(association.CatalogType, resources)
                : resources.GetString(obj.LivelyInfo.Type);
            SourceName = association?.CatalogSource.HasValue == true
                ? OnlineWallpaperItem.GetSourceName(association.CatalogSource, resources)
                : obj.LivelyInfo.Contact;
            SourceUrl = OnlineWallpaperItem.GetHttpUri(association?.SourceUrl) ?? GetLegacyContactUri(obj.LivelyInfo.Contact);
            Copyright = string.IsNullOrWhiteSpace(association?.Copyright) ? obj.Author : association.Copyright;
            CopyrightLink = OnlineWallpaperItem.GetHttpUri(association?.CopyrightLink);
            LaunchTime = association?.LaunchTime;
            SetLinkAutomationNames(resources);
        }

        public string Title { get; }
        public string Description { get; }
        public string TypeName { get; }
        public string SourceName { get; }
        public Uri SourceUrl { get; }
        public string Copyright { get; }
        public Uri CopyrightLink { get; }
        public string LaunchTime { get; }
        public string SourceLinkAutomationName { get; private set; }
        public string CopyrightLinkAutomationName { get; private set; }
        public bool HasDescription => !string.IsNullOrWhiteSpace(Description);
        public bool HasType => !string.IsNullOrWhiteSpace(TypeName);
        public bool HasSource => !string.IsNullOrWhiteSpace(SourceName);
        public bool HasCopyright => !string.IsNullOrWhiteSpace(Copyright);
        public bool HasLaunchTime => !string.IsNullOrWhiteSpace(LaunchTime);
        public bool ShowSourceLink => HasSource && SourceUrl != null;
        public bool ShowSourceText => HasSource && SourceUrl == null;
        public bool ShowCopyrightLink => HasCopyright && CopyrightLink != null;
        public bool ShowCopyrightText => HasCopyright && CopyrightLink == null;
        public string Desc { get; }
        public string Author { get; }
        public Uri SrcWebsite { get; }
        public WallpaperType Type { get; }
        public string Contact { get; }
        public bool IsInstalled { get; }
        public string DirectorySize { get; }

        private static Uri GetLegacyContactUri(string contact)
        {
            if (!LinkUtil.TrySanitizeUrl(contact, out var uri) ||
                uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps ||
                !string.IsNullOrEmpty(uri.UserInfo))
                return null;
            return uri;
        }

        private void SetLinkAutomationNames(IResourceService resources)
        {
            if (ShowSourceLink)
                SourceLinkAutomationName = string.Format(CultureInfo.CurrentCulture,
                    resources.GetString("OnlineWallpaperSourceLinkAutomationName"), SourceName);
            if (ShowCopyrightLink)
                CopyrightLinkAutomationName = string.Format(CultureInfo.CurrentCulture,
                    resources.GetString("OnlineWallpaperCopyrightLinkAutomationName"), Copyright);
        }
    }
}
