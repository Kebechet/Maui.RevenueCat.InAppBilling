[!["Buy Me A Coffee"](https://www.buymeacoffee.com/assets/img/custom_images/orange_img.png)](https://www.buymeacoffee.com/kebechet)

# Maui.RevenueCat.InAppBilling

[![NuGet Version](https://img.shields.io/nuget/v/Kebechet.Maui.RevenueCat.InAppBilling)](https://www.nuget.org/packages/Kebechet.Maui.RevenueCat.InAppBilling/)
[![NuGet Downloads](https://img.shields.io/nuget/dt/Kebechet.Maui.RevenueCat.InAppBilling)](https://www.nuget.org/packages/Kebechet.Maui.RevenueCat.InAppBilling/)
![Last updated (main)](https://img.shields.io/github/last-commit/Kebechet/Maui.RevenueCat.InAppBilling/main?label=last%20updated)
[![Twitter](https://img.shields.io/twitter/url/https/twitter.com/samuel_sidor.svg?style=social&label=Follow%20samuel_sidor)](https://x.com/samuel_sidor)

> 💼 **Need a developer for a Blazor or .NET MAUI Blazor Hybrid app?** I wrote this package and contribute to .NET MAUI. [Contact me →](https://www.linkedin.com/in/samuel-sidor/)

A .NET MAUI wrapper library for [RevenueCat](https://www.revenuecat.com/) in-app purchases. Provides a unified C# API that abstracts away the need for you to use platform-specific code from [Android](https://github.com/Kebechet/Maui.RevenueCat.InAppBilling/tree/main/src/Maui.RevenueCat.Android) and [iOS](https://github.com/Kebechet/Maui.RevenueCat.InAppBilling/tree/main/src/Maui.RevenueCat.iOS) native bindings.

## Features

- Unified API for iOS, Android and Mac Catalyst in-app purchases
- Subscription and one-time purchase support
- User authentication (anonymous and identified users)
- Subscription status and entitlement checking
- Trial/intro discount eligibility
- Subscriber attributes management
- [Test Store](#test-store-api-keys) `test_…` keys work in **Release** builds on iOS - the shipped xcframework is built from source with `BYPASS_SIMULATED_STORE_RELEASE_CHECK`, so it does not force-close the app
- Stub implementation for Windows (for development convenience)

## Installation

```bash
dotnet add package Kebechet.Maui.RevenueCat.InAppBilling
```

## Quick Start

### 1. Register the service

In your `MauiProgram.cs`:

```csharp
builder.Services.AddRevenueCatBilling();
```

### 2. Inject and initialize

In `App.xaml.cs`, inject `IRevenueCatBilling` and initialize in `OnStart()`:

```csharp
public partial class App : Application
{
    private readonly IRevenueCatBilling _revenueCat;

    public App(IRevenueCatBilling revenueCat)
    {
        InitializeComponent();
        _revenueCat = revenueCat;
    }

    protected override void OnStart()
    {
        var revenueCatApiKey = string.Empty;

#if __ANDROID__
        revenueCatApiKey = "<your-android-api-key>";
#elif __IOS__
        revenueCatApiKey = "<your-ios-api-key>";
#endif

        _revenueCat.Initialize(revenueCatApiKey);
        base.OnStart();
    }
}
```

> **Important**: Initialize must be called in `OnStart()`, not in the constructor.

> **Tip**: If you already know your user's ID at startup, use `Initialize(revenueCatApiKey, appUserId)` instead - RevenueCat then never creates an anonymous user (`$RCAnonymousID:...`), so your custom ID won't show up as an alias of an anonymous customer.

### Test Store API keys

RevenueCat's [Test Store](https://www.revenuecat.com/docs/test-and-launch/sandbox/test-store) lets you exercise the full purchase flow without configuring App Store Connect / Play Console products. Test Store keys start with `test_`.

This wrapper ships an iOS xcframework built **from source** with the `BYPASS_SIMULATED_STORE_RELEASE_CHECK` Swift compilation flag, so a `test_…` key works on iOS Release builds too — it does **not** force-close the app. No code changes are required on your side; just pass the `test_…` key to `Initialize(...)`.

On Android no such rebuild is needed: the RevenueCat SDK ships as a normal AAR (Kotlin bytecode), so its test-key check runs against the consuming app's build at runtime rather than being compiled into the library — a prebuilt AAR doesn't carry the always-on guard the prebuilt iOS framework did. Test Store support does require RevenueCat Android SDK **9.9.0+**; this binding ships upstream SDK **11.1.0** (binding package `11.1.0`), so `test_…` keys work out of the box in Debug builds (see issue [#95](https://github.com/Kebechet/Maui.RevenueCat.InAppBilling/issues/95), resolved by the 10.1.2 SDK bump). In a Release build of your app, RevenueCat refuses the key with a `ConfigurationError` ("Test Store API key used in release build"). The same "don't ship a `test_` key to production" guidance applies on both platforms.

See [src/Maui.RevenueCat.iOS/README.md](src/Maui.RevenueCat.iOS/README.md#test-store-api-key-support-bypass_simulated_store_release_check) for the build-time details and issue [#116](https://github.com/Kebechet/Maui.RevenueCat.InAppBilling/issues/116) for context.

### Debug logs

RevenueCat's debug logs are off by default. Enable them explicitly, for example only in your Debug builds:

```csharp
#if DEBUG
builder.Services.AddRevenueCatBilling(forceEnableDebugLogs: true);
#else
builder.Services.AddRevenueCatBilling();
#endif
```

Where to read them:
- **Android:** logcat, filter by `Purchases`.
- **iOS:** the device's system log, not the Visual Studio output window. Open it in Xcode → Window → Devices and Simulators → Open Console, or in Console.app on the Mac, and filter by `Purchases`.

When offerings come back empty with a configuration error, the logs show which product identifiers RevenueCat requested from the store. See [Why are offerings empty?](https://rev.cat/why-are-offerings-empty) and issue [#127](https://github.com/Kebechet/Maui.RevenueCat.InAppBilling/issues/127).

## API Reference

### Initialization & State

| Method | Description |
|--------|-------------|
| `Initialize(string apiKey)` | Initialize RevenueCat with your platform-specific API key |
| `Initialize(string apiKey, string appUserId)` | Initialize with a custom App User ID - no anonymous user is created, so no alias is added later |
| `IsInitialized()` | Check if the SDK has been initialized |
| `IsAnonymous()` | Check if current user is anonymous |
| `GetAppUserId()` | Get the current user ID |

### Offerings & Products

| Method | Description |
|--------|-------------|
| `GetOfferings(bool forceRefresh = false)` | Fetch available offerings and packages. `Value` is `List<OfferingDto>`. Each package's `Product.FreeTrialPeriod` is the free trial a purchase starts for the current user, or `null` when there is none or the user can no longer get it (see [Free trials](#free-trials)) |
| `CheckTrialOrIntroDiscountEligibility(List<string> identifiers)` | Check eligibility for trials/intro pricing. `Value` is `Dictionary<string, IntroElegibilityStatus>`. Apple platforms only (iOS and Mac Catalyst); throws `NotImplementedException` on Android |

### Free trials

`ProductDto.FreeTrialPeriod` says how long the free trial is that a purchase of the product starts for the current user (`Value=2, Unit=Week` for two weeks). Show a trial on a paywall only when it is set: a user who already had the trial no longer gets it, and the store charges them at once.

- **Android**: the trial of the product's default subscription option, the one a purchase of the package uses. Google Play leaves out the offers a user is not eligible for, so a user who already used a "New customer acquisition" trial gets `null`. An offer with "Developer determined" eligibility is always listed, so the wrapper cannot tell for those ([RevenueCat: Google Play offers](https://www.revenuecat.com/docs/subscription-guidance/subscription-offers/google-play-offers)).
- **iOS and Mac Catalyst**: the product's introductory offer when it is a free trial, kept only when RevenueCat reports the user as `Eligible`. `Unknown`, `Ineligible` or a failed check gives `null`, as in [RevenueCat's own example](https://www.revenuecat.com/docs/subscription-guidance/subscription-offers). `GetOfferings()` checks eligibility when it fetches the offerings and keeps a definite answer with them until `GetOfferings(forceRefresh: true)`. While any answer is `Unknown` or the check failed, every later `GetOfferings()` asks again, so a StoreKit hiccup does not hide the trial for the rest of the session.
- **Windows and other platforms**: always `null`.

### Purchases

| Method | Description |
|--------|-------------|
| `PurchaseProduct(PackageDto package)` | Initiate a purchase flow. Returns `PurchaseResultDto` - `Value` is the refreshed `CustomerInfoDto`, plus a `Transaction` |
| `GetActiveSubscriptions()` | Get list of active subscription identifiers. `Value` is `List<string>` |
| `GetAllPurchasedIdentifiers()` | Get all purchased product identifiers. `Value` is `List<string>` |
| `GetPurchaseDateForProductIdentifier(string productSku)` | Get purchase date for a specific product. `Value` is `DateTime?`; null means never purchased |
| `RestoreTransactions()` | Restore previous purchases. `Value` is `CustomerInfoDto` |

### User Management

| Method | Description |
|--------|-------------|
| `Login(string appUserId)` | Log in an identified user. `Value` is `CustomerInfoDto` |
| `Logout()` | Log out and create anonymous user. `Value` is `CustomerInfoDto`. When the user is already anonymous, nothing is logged out and it succeeds with the cached customer info, so calling it twice is safe. `Value` is null if nothing is cached, or if the user was logged out but the new customer info could not be fetched, such as offline |
| `GetCustomerInfo(CustomerInfoFetchPolicy fetchPolicy = CachedOrFetched)` | Get current customer info and entitlements. `Value` is `CustomerInfoDto`. The default may return stale cached data - see [Customer Info Caching](#customer-info-caching) |
| `GetManagementSubscriptionUrl()` | Get URL for subscription management. `Value` is `string?`; null means no store-managed subscription |
| `ShowManageSubscriptions()` | Show the store's own subscription management screen: the App Store's sheet on iOS and Mac Catalyst, the subscription's Google Play page on Android. The result carries no `Value`. On Android it fails with `UnsupportedError` when the user has no store-managed subscription, including every Test Store subscription |

### Customer Info Caching

The RevenueCat SDK caches customer info on the device and treats it as stale after 5 minutes while the app is in the foreground ([RevenueCat docs](https://www.revenuecat.com/docs/customers/customer-info)), but only after 25 hours while it is in the background (an iOS sandbox build keeps 5 minutes). `fetchPolicy` decides whether `GetCustomerInfo` answers from that cache:

| `CustomerInfoFetchPolicy` | Behavior |
|---------------------------|----------|
| `CachedOrFetched` (default) | Returns the cache even when stale; waits for a fetch only when nothing is cached. A stale cache is also refreshed in the background, but this call still returns the stale data |
| `FetchCurrent` | Always fetches from RevenueCat. Fails when offline |
| `NotStaleCachedOrFetched` | Returns the cache while it is fresh, otherwise fetches. Never returns stale data - fails instead when the fetch fails |
| `FromCacheOnly` | Never fetches. Fails when nothing is cached |

A failed call sets `Error` to `CustomerInfoError` when `FromCacheOnly` finds nothing cached. A fetch that fails because the device is offline sets `NetworkError` on Android and `OfflineConnectionError` on iOS.

```csharp
// e.g. after the user bought on the web, so the device cache cannot know about it yet
var customerInfoResult = await _revenueCat.GetCustomerInfo(CustomerInfoFetchPolicy.FetchCurrent);
```

`PurchaseProduct()` and `RestoreTransactions()` already return fresh customer info, and so do `Login()` when it switches to a different app user ID and `Logout()` when it logs an identified user out. `Login()` with the ID that is already logged in reads with `CachedOrFetched` instead, and `Logout()` of an already anonymous user with `FromCacheOnly`, so they can return stale data - follow them with `GetCustomerInfo(CustomerInfoFetchPolicy.FetchCurrent)` when that matters. `GetActiveSubscriptions()`, `GetAllPurchasedIdentifiers()`, `GetPurchaseDateForProductIdentifier()` and `GetManagementSubscriptionUrl()` always read with `CachedOrFetched`.

### Subscriber Attributes

| Method | Description |
|--------|-------------|
| `SetEmail(string email)` | Set user's email |
| `SetDisplayName(string name)` | Set user's display name |
| `SetPhoneNumber(string phone)` | Set user's phone number |
| `SetAttributes(IDictionary<string, string> attributes)` | Set custom attributes |
| `CollectDeviceIdentifiers()` | Set the device's identifiers as attributes, see [Device Identifiers](#device-identifiers) |

### Device Identifiers

Attribution integrations such as [RevenueCat's Meta Ads integration](https://www.revenuecat.com/docs/integrations/attribution/meta-ads) use device identifiers to match a user. `CollectDeviceIdentifiers()` sets them on the current user:

| Platform | Attributes |
|----------|------------|
| iOS, Mac Catalyst | `$idfa`, `$idfv`, `$ip`, `$deviceVersion` |
| Android | `$gpsAdId`, `$ip`, `$deviceVersion` |
| Windows and others | none, the call does nothing |

Call it after `Initialize`. **Getting the user's consent before calling it is your responsibility.** RevenueCat's Android SDK warns against calling it in apps that target children.

- iOS: `$idfa` needs your app to link the `AdSupport` framework, which the RevenueCat SDK does not link itself. From iOS 14.5 its value is usable only after the user authorizes App Tracking Transparency. The method does not show that prompt, so call it again once the user grants it.
- Android: `$gpsAdId` is left out when there is no advertising ID to read: the user deleted it or opted out, Google Play services cannot provide it, or your app targets Android 13 or later without the `com.google.android.gms.permission.AD_ID` permission. A dependency of the Android binding declares that permission, so it is merged into your app unless you remove it. The Android ID is not collected.

## Example: Complete Purchase Flow

```csharp
public class PurchaseService
{
    private readonly IRevenueCatBilling _revenueCat;

    public PurchaseService(IRevenueCatBilling revenueCat)
    {
        _revenueCat = revenueCat;
    }

    public async Task<bool> PurchaseSubscription()
    {
        var offeringsResult = await _revenueCat.GetOfferings();
        var offerings = offeringsResult.Value;
        if (offeringsResult.IsError || offerings is null || !offerings.Any())
            return false;

        var defaultOffering = offerings.FirstOrDefault(o => o.IsCurrent);
        var monthlyPackage = defaultOffering?.AvailablePackages
            .FirstOrDefault(p => p.Identifier == "monthly");

        if (monthlyPackage == null)
            return false;

        var result = await _revenueCat.PurchaseProduct(monthlyPackage);

        if (result.IsSuccess)
        {
            // Purchase successful
            return true;
        }

        if (result.Error == PurchaseErrorStatus.PurchaseCancelledError)
        {
            // User cancelled - not an error
            return false;
        }

        // Handle other errors
        Console.WriteLine($"Purchase failed: {result.Error}");
        return false;
    }

    public async Task<bool> HasActiveSubscription(string entitlementId)
    {
        var customerInfoResult = await _revenueCat.GetCustomerInfo();
        return customerInfoResult.Value?.ActiveSubscriptions
            .Any(e => e == entitlementId) ?? false;
    }
}
```

## Platform Support

| Platform | Support |
|----------|---------|
| Android | Full implementation |
| iOS | Full implementation |
| Windows | Stub (returns defaults) |
| MacCatalyst | Full implementation (shares the iOS implementation) |

Stub implementations return a successful result (`IsSuccess == true`, no `Error`) whose `Value` is
an empty collection, an empty `CustomerInfoDto`, `string.Empty` for the storefront country code, or
`null` for `GetManagementSubscriptionUrl()` and `GetPurchaseDateForProductIdentifier()`. This allows
you to build and test on Windows without platform conditionals.

## Error Handling

The library follows a non-throwing approach for runtime errors:

- **Exceptions are thrown only** for developer mistakes (e.g., calling methods before `Initialize()`)
- **Runtime errors** (network issues, store problems, etc.) come back as a failed result

Every asynchronous member returns a named result DTO built on
[`DataResult<TValue, PurchaseErrorStatus>`](https://github.com/Kebechet/Types.Result) from the
`Kebechet.Types.Result` package, so they are all branched on the same way:

```csharp
var restoreResult = await _revenueCat.RestoreTransactions();

if (restoreResult.IsSuccess)
{
    var activeSubscriptions = restoreResult.Value?.ActiveSubscriptions;
}
else
{
    Console.WriteLine($"Restore failed: {restoreResult.Error} {restoreResult.ErrorException?.Message}");
}
```

| Member | Meaning |
|--------|---------|
| `IsSuccess` / `IsError` | Whether the call produced a failure |
| `Error` | The `PurchaseErrorStatus` to branch on - a closed, documented set you can `switch` over exhaustively |
| `ErrorException` | The raw store SDK exception, for logs and diagnostics. Never surface it to users |
| `Value` | The payload. Only meaningful when `IsSuccess`, and **`IsSuccess` does not narrow it** - null-check it |

The result DTOs are thin named subclasses, so signatures stay readable and each type documents its
own payload:

| Result DTO | `Value` | Returned by |
|------------|---------|-------------|
| `CanMakePaymentsResultDto` | `bool` | `CanMakePayments()` |
| `IntroEligibilityResultDto` | `Dictionary<string, IntroElegibilityStatus>` | `CheckTrialOrIntroDiscountEligibility()` |
| `OfferingsResultDto` | `List<OfferingDto>` | `GetOfferings()` |
| `ProductIdentifiersResultDto` | `List<string>` | `GetActiveSubscriptions()`, `GetAllPurchasedIdentifiers()` |
| `PurchaseDateResultDto` | `DateTime?` | `GetPurchaseDateForProductIdentifier()` |
| `ManagementUrlResultDto` | `string?` | `GetManagementSubscriptionUrl()` |
| `ManageSubscriptionsResultDto` | none (a `Result<PurchaseErrorStatus>`) | `ShowManageSubscriptions()` |
| `StorefrontResultDto` | `string?` | `GetStorefrontCountryCode()` - empty string when the storefront is not yet known |
| `CustomerInfoResultDto` | `CustomerInfoDto` | `Login()`, `Logout()`, `RestoreTransactions()`, `GetCustomerInfo()` |
| `PurchaseResultDto` | `CustomerInfoDto` | `PurchaseProduct()` - carries the same payload as `CustomerInfoResultDto` plus a `Transaction`, but is a sibling of it, not a subclass |

`ErrorException.Message` is platform-specific and may include the RevenueCat backend code and
message (e.g. `7255 alias limit reached`), but that is not guaranteed - branch on `Error`, log
`ErrorException`.

Only `PurchaseProduct()` has a user-facing cancel. On every other member,
`PurchaseCancelledError` means the `CancellationToken` you passed fired - not that the user
cancelled anything.

### Common Error Codes

| Error | Description |
|-------|-------------|
| `PurchaseCancelledError` | User cancelled the purchase |
| `StoreProblemError` | Issue with the app store |
| `NetworkError` | Network connectivity issue |
| `ProductAlreadyPurchasedError` | Product was already purchased |
| `PaymentPendingError` | Payment is pending (e.g., awaiting approval) |

See [PurchaseErrorStatus](src/Maui.RevenueCat.InAppBilling/Enums/PurchaseErrorStatus.cs) for the complete list.

## Credits

- Native bindings for [Android](https://github.com/Kebechet/Maui.RevenueCat.InAppBilling/tree/main/src/Maui.RevenueCat.Android) and [iOS](https://github.com/Kebechet/Maui.RevenueCat.InAppBilling/tree/main/src/Maui.RevenueCat.iOS) inspired by [thisisthekap](https://github.com/thisisthekap)'s Xamarin bindings
- Abstraction layer based on [RevenueCatXamarin](https://github.com/BillFulton/RevenueCatXamarin) by [BillFulton](https://github.com/BillFulton)

## Contributing

Issues and pull requests are welcome. See [CONTRIBUTING.md](CONTRIBUTING.md) for what the repository accepts and how to build and test a change.

## License

This project is licensed under the [MIT License](LICENSE.txt).
