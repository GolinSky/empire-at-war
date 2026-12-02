using System;

namespace EmpireAtWar.Services.SceneService
{
    public interface ISceneService
    {
        event Action<SceneType> OnSceneActivation;
        SceneType TargetScene { get; }
        bool IsSceneLoaded { get; }
        void LoadScene(SceneType sceneType);
        void ActivateScene();
    }
}
