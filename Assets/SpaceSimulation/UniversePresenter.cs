using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(10000)]
public sealed class UniversePresenter : MonoBehaviour
{
    private static UniversePresenter instance;

    private readonly List<IUniverseObject> tracked = new List<IUniverseObject>(64);

    public static UniversePresenter Instance => instance;

    public static UniversePresenter EnsureExists()
    {
        if (instance != null)
            return instance;

        UniversePresenter existing = FindFirstObjectByType<UniversePresenter>();
        if (existing != null)
        {
            instance = existing;
            return instance;
        }

        GameObject host = new GameObject("Universe Presenter");
        instance = host.AddComponent<UniversePresenter>();
        return instance;
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }

    public void Register(IUniverseObject obj)
    {
        if (obj != null && !tracked.Contains(obj))
            tracked.Add(obj);
    }

    public void Unregister(IUniverseObject obj)
    {
        tracked.Remove(obj);
    }

    private void Update()
    {
        float fixedDt = Time.fixedDeltaTime;
        double alpha = fixedDt > 0f
            ? Mathf.Clamp01((Time.time - Time.fixedTime) / fixedDt)
            : 1d;

        for (int i = tracked.Count - 1; i >= 0; i--)
        {
            IUniverseObject obj = tracked[i];
            if (!(obj is UnityEngine.Object unityObj) || unityObj == null)
            {
                tracked.RemoveAt(i);
                continue;
            }
            obj.Present(alpha);
        }
    }
}
