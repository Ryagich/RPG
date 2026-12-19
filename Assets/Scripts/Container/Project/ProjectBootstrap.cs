using UnityEngine;

namespace Container.Project
{
    public static class ProjectBootstrap
    {
        public static ProjectLifetimeScope LoadProjectScopePrefab() =>
            Resources.Load<ProjectLifetimeScope>("Project/ProjectLifetimeScope");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            if (ProjectLifetimeScope.Instance != null)
            {
                return;
            }

            var prefab = LoadProjectScopePrefab();

            if (prefab == null)
            {
                Debug.LogError("ProjectLifetimeScope prefab not found in Resources!");
                return;
            }

            var scope = Object.Instantiate(prefab);
            scope.name = prefab.name;
        }
    }
}
