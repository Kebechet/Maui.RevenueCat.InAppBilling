using Maui.RevenueCat.InAppBilling.Enums;
using Maui.RevenueCat.InAppBilling.Extensions;
using Maui.RevenueCat.InAppBilling.Models;
using Microsoft.Extensions.Logging;
using System.Runtime.CompilerServices;
using Types.Result;

namespace Maui.RevenueCat.InAppBilling.Services;

public partial class RevenueCatBilling : IRevenueCatBilling
{
    private readonly ILogger<RevenueCatBilling> _logger;
    private readonly SequentialRunner _sequentialRunner = new();
    private Task<CustomerInfoDto>? _lastLogin;

    private static bool _isInstanceCreated = false;
    private volatile bool _isInitialized = false;

    public RevenueCatBilling(ILogger<RevenueCatBilling> logger)
    {
        if (_isInstanceCreated)
        {
            throw new InvalidOperationException($"You shouldn't create more instances of class RevenueCatBilling.");
        }

        _logger = logger;

        _isInstanceCreated = true;
    }

    public bool IsInitialized() => _isInitialized;
    public partial bool IsAnonymous();
    public partial string GetAppUserId();
    public partial Task<CanMakePaymentsResultDto> CanMakePayments(CancellationToken cancellationToken);

    public partial void Initialize(string apiKey);
    public partial void Initialize(string apiKey, string appUserId);

    public partial Task<IntroEligibilityResultDto> CheckTrialOrIntroDiscountEligibility(List<string> identifiers, CancellationToken cancellationToken);
    public partial Task<OfferingsResultDto> GetOfferings(bool forceRefresh, CancellationToken cancellationToken);
    public partial Task<PurchaseResultDto> PurchaseProduct(PackageDto packageToPurchase, CancellationToken cancellationToken);
    public partial Task<ProductIdentifiersResultDto> GetActiveSubscriptions(CancellationToken cancellationToken);
    public partial Task<ProductIdentifiersResultDto> GetAllPurchasedIdentifiers(CancellationToken cancellationToken);
    public partial Task<PurchaseDateResultDto> GetPurchaseDateForProductIdentifier(string productIdentifier, CancellationToken cancellationToken);
    public partial Task<ManagementUrlResultDto> GetManagementSubscriptionUrl(CancellationToken cancellationToken);
    public partial Task<ManageSubscriptionsResultDto> ShowManageSubscriptions(CancellationToken cancellationToken);
    public partial Task<CustomerInfoResultDto> RestoreTransactions(CancellationToken cancellationToken);
    public partial Task<CustomerInfoResultDto> GetCustomerInfo(CustomerInfoFetchPolicy fetchPolicy, CancellationToken cancellationToken);
    public partial Task<StorefrontResultDto> GetStorefrontCountryCode(CancellationToken cancellationToken);

    // Subscriber Attributes
    public partial void SetEmail(string email);
    public partial void SetDisplayName(string name);
    public partial void SetPhoneNumber(string phone);
    public partial void SetAttributes(IDictionary<string, string> attributes);
    public partial void CollectDeviceIdentifiers();

    internal static partial void EnableDebugLogs(bool enable);

    private partial Task<CustomerInfoDto> LoginInternal(string appUserId);
    private partial Task<CustomerInfoDto> LogoutInternal();
    private partial Task<CustomerInfoDto> GetCachedCustomerInfoInternal();

    private bool _isLoginRunning => _lastLogin is not null && !_lastLogin.IsCompleted;

    /// <summary>
    /// Being anonymous is not enough, because a login that outlasts its turn in <see cref="SequentialRunner"/> still logs
    /// the user in once it finishes.
    /// </summary>
    private bool _isLoggedOut => IsAnonymous() && !_isLoginRunning;

    public async Task<CustomerInfoResultDto> Login(string appUserId, CancellationToken cancellationToken)
    {
        try
        {
            var customerInfo = await _sequentialRunner.Run(
                SequentialCategory.Auth,
                () => _lastLogin = LoginInternal(appUserId),
                cancellationToken);

            return new() { Value = customerInfo };
        }
        catch (Exception ex)
        {
            return new() { Error = LogAndMapError(ex), ErrorException = ex };
        }
    }

    public async Task<CustomerInfoResultDto> Logout(CancellationToken cancellationToken)
    {
        try
        {
            var customerInfo = await _sequentialRunner.Run(
                SequentialCategory.Auth,
                EnsureLoggedOut,
                cancellationToken);

            return new() { Value = customerInfo };
        }
        catch (Exception ex)
        {
            return new() { Error = LogAndMapError(ex), ErrorException = ex };
        }
    }

    /// <summary>
    /// RevenueCat refuses to log out an anonymous user, so for one this returns the cached customer info, or null when
    /// nothing is cached.
    /// </summary>
    private async Task<CustomerInfoDto?> EnsureLoggedOut()
    {
        if (_isLoggedOut)
        {
            _logger.LogDebug("Logout skipped: the RevenueCat user is already anonymous.");
            return await GetCachedCustomerInfoOrNull();
        }

        try
        {
            return await LogoutInternal();
        }
        catch (Exception ex) when (_isLoggedOut)
        {
            // RevenueCat logs the user out before it fetches the new customer info, so offline only the fetch fails.
            _logger.LogDebug(ex, "Logged out, but without new customer info.");
            return await GetCachedCustomerInfoOrNull();
        }
    }

    private async Task<CustomerInfoDto?> GetCachedCustomerInfoOrNull()
    {
        try
        {
            return await GetCachedCustomerInfoInternal();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "The customer info of the anonymous user is not cached.");
            return null;
        }
    }

    private PurchaseErrorStatus LogAndMapError(Exception exception, [CallerMemberName] string operationName = "")
    {
        var errorStatus = exception.ToPurchaseErrorStatus();

        if (errorStatus == PurchaseErrorStatus.PurchaseCancelledError)
        {
            _logger.LogDebug(exception, "{operationName} was cancelled.", operationName);
        }
        else
        {
            _logger.LogError(exception, "{operationName} failed.", operationName);
        }

        return errorStatus;
    }
}
