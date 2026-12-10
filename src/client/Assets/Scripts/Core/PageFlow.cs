using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace EsportsTraining.Client.Core
{
    public enum AppPage
    {
        Home,
        TrainingSetup,
        Training,
        Result,
        History,
        Leaderboard,
        Settings
    }

    public enum OverlayKind
    {
        Message,
        ConfirmExit
    }

    public sealed class PageFlow
    {
        private static readonly IReadOnlyDictionary<AppPage, AppPage[]> AllowedTransitions =
            new ReadOnlyDictionary<AppPage, AppPage[]>(new Dictionary<AppPage, AppPage[]>
            {
                { AppPage.Home, new[] { AppPage.TrainingSetup, AppPage.History, AppPage.Leaderboard, AppPage.Settings } },
                { AppPage.TrainingSetup, new[] { AppPage.Home, AppPage.Training } },
                { AppPage.Training, new[] { AppPage.Result } },
                { AppPage.Result, new[] { AppPage.Home, AppPage.TrainingSetup, AppPage.History, AppPage.Leaderboard } },
                { AppPage.History, new[] { AppPage.Home } },
                { AppPage.Leaderboard, new[] { AppPage.Home } },
                { AppPage.Settings, new[] { AppPage.Home } }
            });

        private readonly List<OverlayKind> _overlays = new List<OverlayKind>();
        private readonly ReadOnlyCollection<OverlayKind> _readOnlyOverlays;

        public AppPage CurrentPage { get; private set; } = AppPage.Home;
        public IReadOnlyList<OverlayKind> Overlays { get { return _readOnlyOverlays; } }

        public PageFlow()
        {
            _readOnlyOverlays = _overlays.AsReadOnly();
        }

        public bool CanNavigate(AppPage destination)
        {
            AppPage[] destinations;
            return _overlays.Count == 0 && destination != CurrentPage &&
                   AllowedTransitions.TryGetValue(CurrentPage, out destinations) &&
                   Array.IndexOf(destinations, destination) >= 0;
        }

        public bool TryNavigate(AppPage destination)
        {
            if (!CanNavigate(destination)) return false;
            CurrentPage = destination;
            return true;
        }

        public bool TryOpenOverlay(OverlayKind overlay)
        {
            if (!Enum.IsDefined(typeof(OverlayKind), overlay) || _overlays.Contains(overlay)) return false;
            _overlays.Add(overlay);
            return true;
        }

        public bool TryCloseTopOverlay(out OverlayKind closedOverlay)
        {
            if (_overlays.Count == 0)
            {
                closedOverlay = default(OverlayKind);
                return false;
            }

            var lastIndex = _overlays.Count - 1;
            closedOverlay = _overlays[lastIndex];
            _overlays.RemoveAt(lastIndex);
            return true;
        }
    }
}
