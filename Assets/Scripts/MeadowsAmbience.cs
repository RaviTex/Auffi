using UnityEngine;

[RequireComponent(typeof(AkGameObj))]
public sealed class MeadowsAmbience : MonoBehaviour
{
    private void Start()
    {
        SoundManager.Instance?.PlayMeadowsAtmosphere(gameObject);
    }

    private void OnDisable()
    {
        if (TryGetComponent(out AkGameObj emitter) && emitter.GameObjIsRegistered())
            SoundManager.Instance?.StopMeadowsAtmosphere(gameObject);
    }
}
