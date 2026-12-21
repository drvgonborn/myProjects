using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Запускает игру в любой сцене: при старте создаёт GameManager, если его ещё нет.
    /// Благодаря этому прототип работает сразу после открытия проекта, без ручной настройки сцены.
    /// </summary>
    public static class GameBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            if (Object.FindFirstObjectByType<GameManager>() != null)
            {
                return;
            }

            new GameObject("GameManager").AddComponent<GameManager>();
        }
    }
}
