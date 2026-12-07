using Maui.RevenueCat.InAppBilling.Services;

namespace Maui.RevenueCat.InAppBilling.Enums;

/// <summary>
/// Operations that <see cref="SequentialRunner"/> runs one at a time.
/// </summary>
internal enum SequentialCategory
{
    /// <summary>
    /// <see cref="IRevenueCatBilling.Login"/> and <see cref="IRevenueCatBilling.Logout"/>. The native SDKs let the two
    /// overlap, and each may change the user only after network calls. A logout that overlaps another call can therefore
    /// decide by a user who is about to change: a second logout gets refused, and a logout during a login finds nothing
    /// to log out.
    /// </summary>
    Auth,
}
