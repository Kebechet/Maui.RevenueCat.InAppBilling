using Maui.RevenueCat.InAppBilling.Enums;
using Maui.RevenueCat.InAppBilling.Models;
using Types.Result;

namespace Maui.RevenueCat.InAppBilling.Services;

/// <summary>
/// Cross-platform RevenueCat billing API.
/// </summary>
/// <remarks>
/// Every asynchronous member returns a <see cref="DataResult{TValue, TError}"/> keyed on
/// <see cref="PurchaseErrorStatus"/>. Read <c>Value</c> only when <c>IsSuccess</c> is true - it is
/// declared nullable and <c>IsSuccess</c> does not narrow it. On failure, <c>Error</c> is the
/// closed, documented failure mode to branch on and <c>ErrorException</c> carries the raw store SDK
/// exception for logs and diagnostics; do not surface it to users.
/// <para>
/// Exceptions are still thrown for developer mistakes, such as calling a member before
/// <see cref="Initialize(string)"/>.
/// </para>
/// <para>
/// None of these operations has a user-facing cancel affordance, so
/// <see cref="PurchaseErrorStatus.PurchaseCancelledError"/> means the supplied
/// <c>CancellationToken</c> fired - except on <see cref="PurchaseProduct"/>, where it is the user
/// dismissing the store sheet.
/// </para>
/// </remarks>
public interface IRevenueCatBilling
{
    bool IsInitialized();
    bool IsAnonymous();
    string GetAppUserId();
    Task<CanMakePaymentsResultDto> CanMakePayments(CancellationToken cancellationToken = default);

    void Initialize(string apiKey);

    /// <summary>
    /// Initializes RevenueCat with a custom App User ID so no anonymous user
    /// (<c>$RCAnonymousID:...</c>) is created. Prefer this overload when the user's ID is
    /// already known at startup; otherwise use <see cref="Initialize(string)"/> and call
    /// <see cref="Login(string, CancellationToken)"/> once the user is identified (which aliases the anonymous ID).
    /// </summary>
    void Initialize(string apiKey, string appUserId);

    /// <summary>
    /// Checks trial or introductory discount eligibility for the given product identifiers.
    /// Apple platforms only (iOS and Mac Catalyst): the underlying RevenueCat API has no
    /// Android equivalent, so the Android implementation throws <see cref="NotImplementedException"/>.
    /// </summary>
    Task<IntroEligibilityResultDto> CheckTrialOrIntroDiscountEligibility(List<string> identifiers, CancellationToken cancellationToken = default);

    Task<OfferingsResultDto> GetOfferings(bool forceRefresh = false, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs the store purchase flow for a package previously returned by <see cref="GetOfferings"/>.
    /// </summary>
    /// <remarks>
    /// <see cref="PurchaseErrorStatus.PurchaseCancelledError"/> here means the user dismissed the
    /// store sheet, which is an expected outcome rather than a fault.
    /// <see cref="PurchaseErrorStatus.PaymentPendingError"/> means the store accepted the purchase
    /// but it has not settled yet.
    /// </remarks>
    Task<PurchaseResultDto> PurchaseProduct(PackageDto packageToPurchase, CancellationToken cancellationToken = default);

    Task<ProductIdentifiersResultDto> GetActiveSubscriptions(CancellationToken cancellationToken = default);
    Task<ProductIdentifiersResultDto> GetAllPurchasedIdentifiers(CancellationToken cancellationToken = default);

    /// <summary>
    /// Purchase date for a product the user owns. A success with a null <c>Value</c> means the
    /// product was never purchased, which is distinct from a failure.
    /// </summary>
    Task<PurchaseDateResultDto> GetPurchaseDateForProductIdentifier(string productSku, CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves the store's subscription-management URL for the current user. A success with a
    /// null <c>Value</c> means the user has no store-managed subscription, which is distinct from
    /// a failure.
    /// </summary>
    Task<ManagementUrlResultDto> GetManagementSubscriptionUrl(CancellationToken cancellationToken = default);

    /// <summary>
    /// Shows the store's own subscription management screen: the App Store's sheet inside the app
    /// on iOS and Mac Catalyst, the subscription's page in Google Play on Android.
    /// </summary>
    /// <remarks>
    /// On iOS the task completes as soon as the sheet is shown, not when the user closes it.
    /// On Android the page comes from the subscription's management URL, so the call fails with
    /// <see cref="PurchaseErrorStatus.UnsupportedError"/> when the user has no store-managed
    /// subscription, which includes every RevenueCat Test Store subscription.
    /// </remarks>
    Task<ManageSubscriptionsResultDto> ShowManageSubscriptions(CancellationToken cancellationToken = default);

    /// <summary>
    /// Logs in an identified user, aliasing any anonymous ID onto it.
    /// </summary>
    /// <remarks>
    /// <see cref="Login"/> and <see cref="Logout"/> run one at a time: a call waits until the one before it finishes or
    /// has run for 30 seconds. Cancelling a call that already runs does not stop RevenueCat from finishing it.
    /// </remarks>
    Task<CustomerInfoResultDto> Login(string appUserId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Logs the current user out and returns to a fresh anonymous App User ID.
    /// </summary>
    /// <remarks>
    /// Idempotent: when the user is already anonymous (see <see cref="IsAnonymous"/>), nothing is logged out and it
    /// succeeds with the cached customer info, which may be stale. <c>Value</c> is null when nothing is cached, or when
    /// the user was logged out but the new customer info could not be fetched, such as offline.
    /// <para>
    /// <see cref="Login"/> and <see cref="Logout"/> run one at a time: a call waits until the one before it finishes or
    /// has run for 30 seconds. Cancelling a call that already runs does not stop RevenueCat from finishing it.
    /// </para>
    /// <para>
    /// Fails with <see cref="PurchaseErrorStatus.LogOutAnonymousUserError"/> when the user is anonymous, but a login that
    /// has run for more than 30 seconds can still log them in.
    /// </para>
    /// </remarks>
    Task<CustomerInfoResultDto> Logout(CancellationToken cancellationToken = default);

    /// <summary>
    /// Restores previous purchases for the current App User ID.
    /// </summary>
    Task<CustomerInfoResultDto> RestoreTransactions(CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the current customer info and entitlements.
    /// </summary>
    /// <remarks>
    /// The default <see cref="CustomerInfoFetchPolicy.CachedOrFetched"/> may return stale cached
    /// data. Pass <see cref="CustomerInfoFetchPolicy.FetchCurrent"/> when the entitlements may
    /// have changed outside the app, such as after a web purchase.
    /// <see cref="PurchaseProduct"/> and <see cref="RestoreTransactions"/> already return fresh customer
    /// info, and so do <see cref="Login"/> when it switches to a different app user ID and
    /// <see cref="Logout"/> when it logs an identified user out. A <see cref="Login"/> with the ID that is
    /// already logged in reads with <see cref="CustomerInfoFetchPolicy.CachedOrFetched"/>, and a
    /// <see cref="Logout"/> of an already anonymous user with <see cref="CustomerInfoFetchPolicy.FromCacheOnly"/>, so
    /// they can return stale data.
    /// </remarks>
    Task<CustomerInfoResultDto> GetCustomerInfo(CustomerInfoFetchPolicy fetchPolicy = CustomerInfoFetchPolicy.CachedOrFetched, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the ISO 3166-1 alpha-2 country code of the user's App Store / Play Store
    /// storefront (e.g. <c>"US"</c>, <c>"CZ"</c>), or an empty string when the platform has not
    /// observed the storefront yet. Independent of the device's
    /// <see cref="System.Globalization.CultureInfo.CurrentCulture"/>.
    /// </summary>
    Task<StorefrontResultDto> GetStorefrontCountryCode(CancellationToken cancellationToken = default);

    // Subscriber Attributes
    void SetEmail(string email);
    void SetDisplayName(string name);
    void SetPhoneNumber(string phone);
    void SetAttributes(IDictionary<string, string> attributes);

    /// <summary>
    /// Sets the device's identifiers as subscriber attributes of the current user, which
    /// attribution integrations such as RevenueCat's Meta Ads integration use for matching.
    /// </summary>
    /// <remarks>
    /// <para>
    /// iOS and Mac Catalyst set <c>$idfa</c>, <c>$idfv</c>, <c>$ip</c> and <c>$deviceVersion</c>.
    /// <c>$idfa</c> needs the app to link the AdSupport framework, which the RevenueCat SDK does
    /// not link itself. From iOS 14.5 its value is usable only after the user authorizes App Tracking
    /// Transparency. This method does not show that prompt, so call it again once the user grants it.
    /// </para>
    /// <para>
    /// Android sets <c>$gpsAdId</c>, <c>$ip</c> and <c>$deviceVersion</c>. <c>$gpsAdId</c> is left out
    /// when there is no advertising ID to read: the user deleted it or opted out, Google Play services
    /// cannot provide it, or the app targets Android 13 or later without the
    /// <c>com.google.android.gms.permission.AD_ID</c> permission. A dependency of the Android binding
    /// declares that permission, so it is merged into the app unless the app removes it.
    /// The Android ID is not collected.
    /// </para>
    /// <para>
    /// Windows and other platforms do nothing.
    /// </para>
    /// <para>
    /// Call it after <see cref="Initialize(string)"/>. Getting the user's consent before calling it is
    /// the caller's responsibility. RevenueCat's Android SDK warns against calling it in apps that
    /// target children.
    /// </para>
    /// </remarks>
    void CollectDeviceIdentifiers();
}
