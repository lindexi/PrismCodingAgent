using System;
using System.Collections.Generic;
using System.Linq;
using PrismCodingAgent.CodingShell.Localizations;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PrismCodingAgent.CodingShell.Services.Integrations;
using PrismCodingAgent.CodingShell.Services.Settings;

namespace PrismCodingAgent.CodingShell.ViewModels;

public sealed class CpaQuotaServiceViewModel : ViewModelBase, IDisposable
{
    private readonly HttpClient _client;
    private CancellationTokenSource? _request;
    private string _address = "";
    private string _managementKey = "";
    private string _name = "";
    private bool _isPrimary;
    private string _status = Lang.Current.Quota.Pending;
    private IReadOnlyList<CpaQuotaWindow> _windows = [];

    internal CpaQuotaServiceViewModel(HttpClient client)
    {
        _client = client;
        RefreshCommand = new SimpleAsyncCommand(() => RefreshAsync());
    }

    public string Address
    {
        get => _address;
        set
        {
            if (!SetField(ref _address, value)) return;
            InvalidateResult();
            if (string.IsNullOrWhiteSpace(Name) && Uri.TryCreate(value, UriKind.Absolute, out var uri))
            {
                string[] parts = uri.Host.Split('.');
                Name = parts.Length >= 2 ? parts[^2] : uri.Host;
            }
        }
    }

    public string ManagementKey
    {
        get => _managementKey;
        set
        {
            if (SetField(ref _managementKey, value)) InvalidateResult();
        }
    }

    internal event EventHandler? SummaryChanged;
    internal event EventHandler? PrimarySelected;

    public string Name
    {
        get => _name;
        set { if (SetField(ref _name, value)) SummaryChanged?.Invoke(this, EventArgs.Empty); }
    }

    public bool IsPrimary
    {
        get => _isPrimary;
        set
        {
            if (!SetField(ref _isPrimary, value)) return;
            if (value) PrimarySelected?.Invoke(this, EventArgs.Empty);
            SummaryChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public string Status
    {
        get => _status;
        private set
        {
            if (SetField(ref _status, value)) OnPropertyChanged(nameof(HasStatus));
        }
    }

    public bool HasStatus => !string.IsNullOrEmpty(Status);
    public SimpleAsyncCommand RefreshCommand { get; }
    public bool HasResults => _windows.Count > 0;

    public string QuotaText => _windows.Count == 0
        ? "—"
        : string.Join(" / ", _windows.Select(window => $"{window.RemainingPercent:0.##}%"));

    public string DetailText => FormatAccountDetails(DateTimeOffset.Now);
    public string TooltipText => FormatAccountDetails(DateTimeOffset.Now);

    public string ObservedText => string.Join
        (" / ", _windows.Select(window => window.ObservedAt).Distinct().Select(Format));

    internal string FormatAccountDetails(DateTimeOffset now)
    {
        return string.Join
        (
            Environment.NewLine + Environment.NewLine, _windows.GroupBy(window => window.Account).Select
            (account =>
                {
                    var windows = account.OrderBy(window => window.WindowMinutes).ToArray();
                    string percentages = string.Join
                        (" / ", windows.Select(window => $"{window.RemainingPercent:0.##}%"));
                    string details = windows.Length == 1
                        ? Lang.Format
                            (Lang.Current.Quota.ResetLine, QuotaTimeFormatter.FormatResetTime(windows[0].ResetAt, now))
                        : string.Join
                        (
                            Environment.NewLine, windows.Select
                            (window => Lang.Format
                                (
                                    Lang.Current.Quota.Window.Detail,
                                    QuotaTimeFormatter.FormatWindowDuration(window.WindowMinutes),
                                    $"{window.RemainingPercent:0.##}%",
                                    QuotaTimeFormatter.FormatResetTime(window.ResetAt, now)
                                )
                            )
                        );
                    return Lang.Format
                        (Lang.Current.Quota.AccountDetails, account.Key, percentages, details).ReplaceLineEndings
                        (Environment.NewLine);
                }
            )
        );
    }

    private static string Format
        (DateTimeOffset? time) => time?.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? Lang.Current.Quota.Unknown;

    internal CpaQuotaConfiguration ToConfiguration() => new(Address, ManagementKey, Name, IsPrimary);

    internal void Load(CpaQuotaConfiguration configuration)
    {
        _address = configuration.Address;
        _managementKey = configuration.ManagementKey;
        _name = configuration.Name;
        IsPrimary = configuration.IsPrimary;
    }

    private void InvalidateResult()
    {
        _request?.Cancel();
        _windows = [];
        Status = Lang.Current.Quota.Pending;
        Publish();
    }

    internal async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (_request is not null) return;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cancellation.CancelAfter(TimeSpan.FromSeconds(30));
        _request = cancellation;
        Status = Lang.Current.Quota.Loading;
        SummaryChanged?.Invoke(this, EventArgs.Empty);
        try
        {
            var result = await CpaQuotaClient.QueryAsync(_client, Address, ManagementKey, cancellation.Token);
            if (cancellation.IsCancellationRequested) return;
            _windows = result;
            Status = result.Count == 0 ? Lang.Current.Quota.Empty : "";
        }
        catch (OperationCanceledException)
        {
            Status = cancellation.IsCancellationRequested
                ? Lang.Current.Quota.Cancelled
                : Lang.Current.Quota.NetworkFailed;
        }
        catch (HttpRequestException exception)
        {
            Status = exception.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                ? Lang.Current.Quota.AuthFailed
                : Lang.Current.Quota.NetworkFailed;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException
                                              or KeyNotFoundException or FormatException)
        {
            Status = Lang.Current.Quota.InvalidResponse;
        }
        catch (ArgumentException exception)
        {
            Status = exception.Message;
        }
        finally
        {
            _request = null;
            Publish();
        }
    }

    internal void UpdateLocalizedResults()
    {
        Publish();
    }

    private void Publish()
    {
        OnPropertyChanged(nameof(HasResults));
        OnPropertyChanged(nameof(QuotaText));
        OnPropertyChanged(nameof(DetailText));
        OnPropertyChanged(nameof(TooltipText));
        OnPropertyChanged(nameof(ObservedText));
        SummaryChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose() => _request?.Cancel();
}