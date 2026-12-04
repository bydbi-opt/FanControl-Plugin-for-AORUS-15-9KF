using System;

namespace FanControl.GigabyteWMI.Core
{
    /// <summary>
    /// Desired fan duty targets. Each fan is INDEPENDENT (9KF has separate CPU/GPU fans);
    /// no mirroring. If a fan has no target, it falls back to a safe duty (see FanStateMachine).
    /// </summary>
    public struct FanTarget : IEquatable<FanTarget>
    {
        public const byte Unset = 255;

        public byte CpuDuty { get; }
        public byte GpuDuty { get; }
        public bool IsResetRequested { get; }

        public FanTarget(byte cpuDuty, byte gpuDuty, bool isResetRequested = false)
        {
            CpuDuty = cpuDuty;
            GpuDuty = gpuDuty;
            IsResetRequested = isResetRequested;
        }

        public static FanTarget Reset => new FanTarget(Unset, Unset, true);

        public bool HasCpuTarget => CpuDuty != Unset;
        public bool HasGpuTarget => GpuDuty != Unset;
        public bool HasAnyTarget => HasCpuTarget || HasGpuTarget;

        // No more mirroring: each fan uses only its own value.
        public byte EffectiveCpuDuty => HasCpuTarget ? CpuDuty : (byte)0;
        public byte EffectiveGpuDuty => HasGpuTarget ? GpuDuty : (byte)0;

        // Max of active duties (used for global tier selection only).
        public byte MaxActiveDuty
        {
            get
            {
                byte c = HasCpuTarget ? CpuDuty : (byte)0;
                byte g = HasGpuTarget ? GpuDuty : (byte)0;
                return Math.Max(c, g);
            }
        }

        public bool Equals(FanTarget other) =>
            CpuDuty == other.CpuDuty &&
            GpuDuty == other.GpuDuty &&
            IsResetRequested == other.IsResetRequested;

        public override bool Equals(object? obj) => obj is FanTarget other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + CpuDuty.GetHashCode();
                hash = hash * 31 + GpuDuty.GetHashCode();
                hash = hash * 31 + IsResetRequested.GetHashCode();
                return hash;
            }
        }

        public static bool operator ==(FanTarget left, FanTarget right) => left.Equals(right);
        public static bool operator !=(FanTarget left, FanTarget right) => !left.Equals(right);
    }
}