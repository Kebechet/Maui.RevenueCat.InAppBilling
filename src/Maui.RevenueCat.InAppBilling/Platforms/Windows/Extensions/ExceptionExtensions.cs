using Maui.RevenueCat.InAppBilling.Enums;

namespace Maui.RevenueCat.InAppBilling.Extensions;

internal static partial class ExceptionExtensions
{
    internal static partial PurchaseErrorStatus ToPurchaseErrorStatus(this Exception exception)
    {
        return exception is OperationCanceledException
            ? PurchaseErrorStatus.PurchaseCancelledError
            : PurchaseErrorStatus.UnknownError;
    }
}
