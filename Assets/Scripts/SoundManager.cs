using System.Collections.Generic;
using UnityEngine;

public sealed class SoundManager : ScriptableObject
{
    private static SoundManager _instance;

    public static SoundManager Instance => _instance != null
        ? _instance
        : _instance = Resources.Load<SoundManager>(nameof(SoundManager));

    [Header("Camera")]
    [SerializeField] private AK.Wwise.Event photoIndicator;
    [SerializeField] private AK.Wwise.Event cameraShutter;
    [SerializeField] private AK.Wwise.Event startPhotoFill;
    [SerializeField] private AK.Wwise.Event stopPhotoFill;
    [SerializeField] private AK.Wwise.RTPC fillMeter;

    [Header("Album")]
    [SerializeField] private AK.Wwise.Event openBook;
    [SerializeField] private AK.Wwise.Event closeBook;
    [SerializeField] private AK.Wwise.Event photoCollected;

    [Header("Walking")]
    [SerializeField] private AK.Wwise.Event startWalking;
    [SerializeField] private AK.Wwise.Event stopWalking;

    [Header("Items and progression")]
    [SerializeField] private AK.Wwise.Event pickup;
    [SerializeField] private AK.Wwise.Switch specialItem;
    [SerializeField] private AK.Wwise.Switch regularItem;
    [SerializeField] private AK.Wwise.Event gateOpened;
    [SerializeField] private AK.Wwise.Event rewardAchieved;

    [Header("Animals and ambience")]
    [SerializeField] private AK.Wwise.Event cowMoo;
    [SerializeField] private AK.Wwise.Event startCowBells;
    [SerializeField] private AK.Wwise.Event stopCowBells;
    [SerializeField] private AK.Wwise.Event meadowsAtmosphere;

    [Header("Additional Wwise events")]
    [SerializeField] private AK.Wwise.Event[] additionalEvents;

    public IReadOnlyList<AK.Wwise.Event> AdditionalEvents => additionalEvents;

    public void PlayPhotoIndicator(GameObject emitter) => photoIndicator?.Post(emitter);
    public void PlayCameraShutter(GameObject emitter) => cameraShutter?.Post(emitter);
    public void SetFillMeter(GameObject emitter, float progress) => fillMeter?.SetValue(emitter, progress);

    public void SetPhotoFillSound(GameObject emitter, bool playing) =>
        (playing ? startPhotoFill : stopPhotoFill)?.Post(emitter);

    public void PlayOpenBook(GameObject emitter) => openBook?.Post(emitter);
    public void PlayCloseBook(GameObject emitter) => closeBook?.Post(emitter);
    public void PlayPhotoCollected(GameObject emitter) => photoCollected?.Post(emitter);

    public void SetWalking(GameObject emitter, bool walking) =>
        (walking ? startWalking : stopWalking)?.Post(emitter);

    public void PlayPickup(GameObject emitter, bool isSpecial)
    {
        (isSpecial ? specialItem : regularItem)?.SetValue(emitter);
        pickup?.Post(emitter);
    }

    public void PlayGateOpened(GameObject emitter) => gateOpened?.Post(emitter);
    public void PlayRewardAchieved(GameObject emitter) => rewardAchieved?.Post(emitter);

    public void PlayCowMoo(GameObject emitter) => cowMoo?.Post(emitter);
    public void SetCowBells(GameObject emitter, bool playing) =>
        (playing ? startCowBells : stopCowBells)?.Post(emitter);

    public void PlayMeadowsAtmosphere(GameObject emitter) => meadowsAtmosphere?.Post(emitter);
    public void StopMeadowsAtmosphere(GameObject emitter) => meadowsAtmosphere?.Stop(emitter);
}
