namespace EmpireAtWar.Platform.Diagnostics
{
    /// <summary>
    /// A step inside a <see cref="LoadingTransition"/>. The order is the column order of
    /// <c>LoadingTransitionCsv.CHECKPOINT_COLUMNS</c>.
    /// </summary>
    public enum LoadingCheckpoint
    {
        // Launch only.
        EngineStarted,
        FirstSceneLoaded,
        AddressablesInitialized,
        ProjectAssetsLoaded,
        ProjectScopeBuilt,
        SettingsApplied,
        LoadingSceneLoaded,
        LoadingSceneFirstFrame,
        PreloadBatch1Done,
        PreloadBatch2Done,
        PreloadBatch3Done,
        TargetSceneLoadStarted,
        TargetSceneActivated,
        BattleScopeConfigured,
        MapLoaded,
        ShotsPrewarmed,
        StationsSpawned,
        SquadronsPrewarmed,
        StartGatePassed,
        FadeOutStarted
    }
}
