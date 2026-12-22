// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.Enhancements;

internal static class Supplies
{
    internal const int Unlimited = 21;
    internal const int MaxSlots = 10;
    internal const float Duration = 4f;
    internal static float Battery(float current, float next, float rate, bool firing) =>
        firing && next < current && rate != 1 ? current - (current - next) * rate : next;

    internal sealed class Hold
    {
        private ulong target;
        private float start, last;
        public float Progress { get; private set; }
        internal bool Advance(ulong id, float now)
        {
            if (id == 0 || id != target || now < last || now - last > .6f)
            {
                target = id;
                start = now;
            }
            last = now;
            Progress = Math.Clamp((now - start) / Duration, 0, 1);
            if (Progress < 1 || id == 0) return false;
            target = 0;
            return true;
        }
    }
}
