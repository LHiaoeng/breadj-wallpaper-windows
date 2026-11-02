using Lively.Models.Enums;

using System;

namespace Lively.Common.Services;

public interface IMainNavigator : INavigator<ContentPageType>
{
    event EventHandler AccountRequested;

    void OpenAccount();
}
