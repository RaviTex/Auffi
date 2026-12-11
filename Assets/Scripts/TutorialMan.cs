using UnityEngine;

public sealed class TutorialMan : Interactable
{
    [SerializeField] private TutorialDirector tutorial;

    public override bool IsInteractionAvailable => tutorial != null && tutorial.CanStartTutorial;

    public override void Interact(PlayerController player)
    {
        if (tutorial != null)
            tutorial.StartTutorial();
    }
}
