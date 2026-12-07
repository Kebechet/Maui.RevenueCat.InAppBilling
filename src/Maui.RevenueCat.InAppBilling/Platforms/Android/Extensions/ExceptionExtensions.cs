using Maui.RevenueCat.InAppBilling.Enums;
using Maui.RevenueCat.InAppBilling.Platforms.Android.Exceptions;
using Maui.RevenueCat.InAppBilling.Platforms.Android.Extensions;

namespace Maui.RevenueCat.InAppBilling.Extensions;

internal static partial class ExceptionExtensions
{
    internal static partial PurchaseErrorStatus ToPurchaseErrorStatus(this Exception exception)
    {
        return exception switch
        {
            // Matched before the code for the same reason as iOS: userCancelled is the
            // authoritative signal, and a missing PurchasesError or Code would otherwise
            // degrade a cancellation into UnknownError.
            PurchasesErrorException { UserCancelled: true } => PurchaseErrorStatus.PurchaseCancelledError,
            PurchasesErrorException purchasesErrorException =>
                purchasesErrorException.PurchasesError?.Code?.ToPurchaseErrorStatus() ?? PurchaseErrorStatus.UnknownError,
            OperationCanceledException => PurchaseErrorStatus.PurchaseCancelledError,
            _ => PurchaseErrorStatus.UnknownError,
        };
    }
}
