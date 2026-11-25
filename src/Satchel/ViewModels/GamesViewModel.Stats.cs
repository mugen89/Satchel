using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>Games → a game's numbers from Steam: reviews, players right now, price, achievements; SteamDB for the history.</summary>
public sealed partial class GamesViewModel
{
    private SteamStatsService StatsService => _steamStats ??= App.Services.GetService<SteamStatsService>() ?? new SteamStatsService(_web);
    private SteamStatsService? _steamStats;
    private int _statsRequest;

    [ObservableProperty] private SteamGameStats? _steamInfo;
    [ObservableProperty] private bool _isLoadingSteam;
    [ObservableProperty] private string _steamInfoMessage = "";

    public bool HasSteamInfo => SteamInfo != null;
    public bool HasSteamId => Selected is { SteamAppId: > 0 };
    public bool CanFindOnSteam => Selected is { SteamAppId: 0 };

    partial void OnSteamInfoChanged(SteamGameStats? value) => OnPropertyChanged(nameof(HasSteamInfo));

    /// <summary>Called when another game is selected.</summary>
    private void OnSelectedForSteam(Game? game)
    {
        OnPropertyChanged(nameof(HasSteamId));
        OnPropertyChanged(nameof(CanFindOnSteam));
        SteamInfo = null;
        SteamInfoMessage = "";
        if (game is { SteamAppId: > 0 }) _ = LoadSteamAsync(game, refresh: false);
    }

    private async Task LoadSteamAsync(Game game, bool refresh)
    {
        int request = ++_statsRequest;
        if (!StatsService.IsAvailable) { SteamInfoMessage = "Online features are off or you're offline."; return; }
        IsLoadingSteam = true;
        SteamInfoMessage = "";
        try
        {
            var stats = await StatsService.GetAsync(game.SteamAppId, refresh);
            if (request != _statsRequest || !ReferenceEquals(Selected, game)) return;
            SteamInfo = stats;
            if (stats == null) SteamInfoMessage = "Steam didn't answer — try again in a moment.";
        }
        finally
        {
            if (request == _statsRequest) IsLoadingSteam = false;
        }
    }

    [RelayCommand]
    private Task RefreshSteam() => Selected is { SteamAppId: > 0 } g ? LoadSteamAsync(g, refresh: true) : Task.CompletedTask;

    [RelayCommand]
    private void OpenSteamDb()
    {
        if (Selected is { SteamAppId: > 0 } g) UiCommands.OpenUrl.Execute(SteamStatsService.SteamDbUrl(g.SteamAppId));
    }

    [RelayCommand]
    private void OpenSteamStore()
    {
        if (Selected is { SteamAppId: > 0 } g) UiCommands.OpenUrl.Execute(SteamStatsService.StoreUrl(g.SteamAppId));
    }

    /// <summary>A game added by hand: find it on Steam by its title, so its numbers can come along.</summary>
    [RelayCommand]
    private async Task FindOnSteam()
    {
        if (Selected is not { } game) return;
        if (!_web.IsAvailable) { _toasts.Info("Online features are off or you're offline"); return; }
        IsLoadingSteam = true;
        List<PickOption> options = [];
        try
        {
            var json = await _web.GetStringAsync($"https://store.steampowered.com/api/storesearch/?term={Uri.EscapeDataString(game.Title)}&l=english&cc=US");
            if (json != null)
            {
                try
                {
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("items", out var items))
                        foreach (var it in items.EnumerateArray())
                        {
                            var name = it.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                            var id = it.TryGetProperty("id", out var i) && i.TryGetInt32(out var v) ? v : 0;
                            if (name.Length > 0 && id > 0) options.Add(new PickOption(name, $"Steam app {id.ToString(CultureInfo.InvariantCulture)}", Glyphs.Game, id));
                        }
                }
                catch (JsonException) { }
            }
        }
        finally { IsLoadingSteam = false; }
        if (options.Count == 0) { _toasts.Info($"Steam doesn't seem to sell “{game.Title}”"); return; }
        if (await _dialogs.ShowAsync(new PickDialogViewModel("Which one is it?", "Its Steam page brings the reviews, player numbers and price.", options, "Search")) is not PickOption { Value: int appId }) return;
        game.SteamAppId = appId;
        if (game.StoreUrl.Length == 0) game.StoreUrl = SteamStatsService.StoreUrl(appId);
        await _store.UpdateAsync(game);
        OnSelectedForSteam(game);
    }
}
