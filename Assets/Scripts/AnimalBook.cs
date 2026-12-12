using System;
using System.Collections.Generic;
using UnityEngine;

public class AnimalBook : MonoBehaviour
{
    [System.Serializable]
    public class BookEntry
    {
        public AnimalDefinition definition;
        [Tooltip("GameObject shown in the book once this animal has been photographed.")]
        public GameObject entryObject;
        [Tooltip("GameObject shown while this animal is still missing (before it has been photographed).")]
        public GameObject missingObject;
        [Tooltip("Highlight shown on a newly added photo until the album has been viewed.")]
        public GameObject unseenGlow;
    }

    public event Action<AnimalDefinition> AnimalUnlocked;

    [Tooltip("Panel shown and hidden with the book toggle. Leave empty to use this GameObject.")]
    [SerializeField] private GameObject panel;
    [SerializeField] private List<BookEntry> entries = new List<BookEntry>();
    [SerializeField] private AlbumPresentation presentation;

    private readonly HashSet<string> _unlocked = new HashSet<string>();

    private GameObject Panel => panel != null ? panel : gameObject;

    public bool IsOpen => presentation != null ? presentation.IsOpen : Panel.activeSelf;

    public bool IsUnlocked(AnimalDefinition definition)
    {
        return definition != null && !string.IsNullOrEmpty(definition.AnimalId) &&
               _unlocked.Contains(definition.AnimalId);
    }

    private void Awake()
    {
        // The panel may start inactive, so unlocks can happen before this runs.
        foreach (BookEntry entry in entries)
        {
            bool unlocked = entry.definition != null && _unlocked.Contains(entry.definition.AnimalId);

            if (entry.entryObject != null)
                entry.entryObject.SetActive(unlocked);

            if (entry.missingObject != null)
                entry.missingObject.SetActive(!unlocked);
        }
    }

    public void Open()
    {
        if (presentation != null)
            presentation.SetOpen(true);
        else
            Panel.SetActive(true);
    }

    public void Close()
    {
        bool wasOpen = IsOpen;
        if (presentation != null)
            presentation.SetOpen(false);
        else
            Panel.SetActive(false);

        if (!wasOpen)
            return;

        foreach (BookEntry entry in entries)
        {
            if (entry.unseenGlow != null)
                entry.unseenGlow.SetActive(false);
        }

        if (presentation != null)
            presentation.SetUnseen(false);
    }

    public void Toggle()
    {
        if (IsOpen)
            Close();
        else
            Open();
    }

    public bool Unlock(AnimalDefinition definition)
    {
        if (definition == null || string.IsNullOrEmpty(definition.AnimalId))
            return false;

        foreach (BookEntry entry in entries)
        {
            if (entry.definition == null || entry.definition.AnimalId != definition.AnimalId)
                continue;

            bool firstUnlock = _unlocked.Add(definition.AnimalId);

            if (entry.entryObject != null)
                entry.entryObject.SetActive(true);

            if (entry.missingObject != null)
                entry.missingObject.SetActive(false);

            if (firstUnlock)
            {
                if (entry.unseenGlow != null)
                    entry.unseenGlow.SetActive(true);
                if (presentation != null)
                    presentation.SetUnseen(true);

                AnimalUnlocked?.Invoke(definition);
            }

            return true;
        }

        return false;
    }
}
