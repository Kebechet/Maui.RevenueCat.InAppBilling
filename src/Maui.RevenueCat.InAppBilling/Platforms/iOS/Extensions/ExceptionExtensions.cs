using Maui.RevenueCat.InAppBilling.Enums;
using Maui.RevenueCat.InAppBilling.Platforms.iOS.Exceptions;
using Maui.RevenueCat.InAppBilling.Platforms.iOS.Extensions;

namespace Maui.RevenueCat.InAppBilling.Extensions;

internal static partial class ExceptionExtensions
{
    internal static partial PurchaseErrorStatus ToPurchaseErrorStatus(this Exception exception)
    {
        return exception switch
        {
            // StoreKit reports a user cancellation with userCancelled set and, in that case, no
            // NSError. The exception constructor only reads PurchasesErrorCode off a non-null
            // NSError, so it stays at its default 0 - which is RCPurchasesErrorCode.UnknownError.
            // UserCancelled is the authoritative signal, so it has to be matched before the code.
            PurchasesErrorException { UserCancelled: true } => PurchaseErrorStatus.PurchaseCancelledError,
            PurchasesErrorException purchasesErrorException => purchasesErrorException.PurchasesErrorCode.ToPurchaseErrorStatus(),
            OperationCanceledException => PurchaseErrorStatus.PurchaseCancelledError,
            _ => PurchaseErrorStatus.UnknownError,
        };
    }
}
