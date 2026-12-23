public enum ItemType
{
    None,
    Camera,
    Apples,
    Key,
    BoltWrench
}

public static class ItemTypeRules
{
    public static bool CanPutDown(this ItemType item)
    {
        return item.CanPickUp();
    }

    public static bool CanPickUp(this ItemType item)
    {
        return item == ItemType.Apples || item == ItemType.Key || item == ItemType.BoltWrench;
    }

    public static bool IsSpecial(this ItemType item)
    {
        return item == ItemType.Key || item == ItemType.BoltWrench;
    }
}
