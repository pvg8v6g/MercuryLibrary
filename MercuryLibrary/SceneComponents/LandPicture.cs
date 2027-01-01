namespace MercuryLibrary.SceneComponents;

/// <summary>
/// One of a land's pictures while it changes: the old one shows until the new one is on the graphics card, so painting never
/// waits for it. A new one that comes while another is being made has its turn after that.
/// </summary>
/// <param name="make">Gets one from the scene's pictures, or starts making it.</param>
/// <param name="giveBack">Tells them one isn't shown here any more.</param>
internal sealed class LandPicture<T>(Func<T, Task<IntPtr>> make, Action<T> giveBack) where T : class
{
    private T? _next;

    /// <summary>The one that shows now.</summary>
    public T? Shown { get; private set; }

    /// <summary>Its view on the graphics card, 0 for none. When it's needed, the first one is waited for.</summary>
    public IntPtr Of(T? picture, bool isNeeded)
    {
        if (picture is null)
        {
            if (_next is not null) giveBack(_next);
            if (Shown is not null) giveBack(Shown);
            (_next, Shown) = (null, null);
            return IntPtr.Zero;
        }

        if (_next is null && !ReferenceEquals(picture, Shown)) _next = picture;
        if (_next is not null)
        {
            var making = make(_next);
            if (making.IsCompleted || (Shown is null && isNeeded))
            {
                if (Shown is not null) giveBack(Shown);
                (Shown, _next) = (_next, null);
            }
        }

        return Shown is null ? IntPtr.Zero : make(Shown).GetAwaiter().GetResult();
    }
}
