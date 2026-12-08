using UnityEngine;

namespace Driving
{
    internal static class CarAccessClips
    {
        const string EntryBodyName = "CarEntryBody", EntryDoorName = "CarEntryDoor";
        const string ExitBodyName = "CarExitBody", ExitDoorName = "CarExitDoor";

        static ResourceRequest entryBody, entryDoor, exitBody, exitDoor;

        internal static void Preload()
        {
            entryBody ??= Resources.LoadAsync<AnimationClip>(EntryBodyName);
            entryDoor ??= Resources.LoadAsync<AnimationClip>(EntryDoorName);
            exitBody ??= Resources.LoadAsync<AnimationClip>(ExitBodyName);
            exitDoor ??= Resources.LoadAsync<AnimationClip>(ExitDoorName);
        }

        internal static AnimationClip EntryBody => Get(entryBody, EntryBodyName);
        internal static AnimationClip EntryDoor => Get(entryDoor, EntryDoorName);
        internal static AnimationClip ExitBody => Get(exitBody, ExitBodyName);
        internal static AnimationClip ExitDoor => Get(exitDoor, ExitDoorName);

        static AnimationClip Get(ResourceRequest request, string assetName) =>
            request != null && request.isDone
                ? request.asset as AnimationClip
                : Resources.Load<AnimationClip>(assetName);
    }
}
