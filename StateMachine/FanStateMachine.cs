using System;
using FanControl.GigabyteWMI.Core;
using FanControl.GigabyteWMI.Hardware;

namespace FanControl.GigabyteWMI.StateMachine
{
    public class FanStateMachine : IFanStateMachine
    {
        private const byte TurboEnterAt = 98;
        private const byte TurboExitBelow = 93;
        private const byte UnsetFallbackDuty = 40;

        private readonly IGigabyteWmiDriver _driver;
        private bool _autoApplied;

        public FanMode CurrentMode { get; private set; } = FanMode.Auto;
        public byte AppliedCpuDuty { get; private set; } = FanTarget.Unset;
        public byte AppliedGpuDuty { get; private set; } = FanTarget.Unset;

        public FanStateMachine(IGigabyteWmiDriver driver, Func<DateTime>? clock = null)
        {
            _driver = driver;
        }

        public void ResetToAuto()
        {
            if (CurrentMode == FanMode.Auto && _autoApplied) return;
            EnterAutoMode();
        }

        public void ProcessTarget(FanTarget target)
        {
            if (target.IsResetRequested || !target.HasAnyTarget)
            {
                ResetToAuto();
                return;
            }

            byte cpu = target.HasCpuTarget ? target.CpuDuty : UnsetFallbackDuty;
            byte gpu = target.HasGpuTarget ? target.GpuDuty : UnsetFallbackDuty;

            bool wantTurbo;
            if (CurrentMode == FanMode.MaxTurbo)
                wantTurbo = cpu >= TurboExitBelow && gpu >= TurboExitBelow;
            else
                wantTurbo = cpu >= TurboEnterAt && gpu >= TurboEnterAt;

            if (wantTurbo)
            {
                if (CurrentMode != FanMode.MaxTurbo)
                    EnterMaxTurbo();
            }
            else
            {
                if (CurrentMode != FanMode.FixedBoost)
                    EnterFixedBoost(cpu, gpu);
                else
                    ApplyPerFanDuty(cpu, gpu);
            }
        }

        public void Heartbeat()
        {
            switch (CurrentMode)
            {
                case FanMode.FixedBoost:
                case FanMode.MaxTurbo:
                    _driver.SetMethod("SetFixedFanStatus", 1);
                    _driver.SetMethod("SetStepFanStatus", 1);
                    _driver.SetMethod("SetAutoFanStatus", 0);

                    if (AppliedCpuDuty != FanTarget.Unset)
                        _driver.SetMethod("SetFixedFanSpeed", DutyTable.ToRegisterSpeed(AppliedCpuDuty));
                    if (AppliedGpuDuty != FanTarget.Unset)
                        _driver.SetMethod("SetGPUFanDuty", DutyTable.ToRegisterSpeed(AppliedGpuDuty));
                    break;
            }
        }

        private void EnterAutoMode()
        {
            _driver.SetMethod("SetTurboMode", 0);
            _driver.SetMethod("SetTppStatus", 0);
            _driver.SetMethod("SetWhisperMode", 0);
            _driver.SetMethod("SetFixedFanStatus", 0);
            _driver.SetMethod("SetStepFanStatus", 0);
            _driver.SetMethod("SetAutoFanStatus", 1);

            CurrentMode = FanMode.Auto;
            _autoApplied = true;
            AppliedCpuDuty = FanTarget.Unset;
            AppliedGpuDuty = FanTarget.Unset;
        }

        private void EnterFixedBoost(byte cpu, byte gpu)
        {
            _driver.SetMethod("SetTurboMode", 0);
            _driver.SetMethod("SetTppStatus", 0);
            _driver.SetMethod("SetWhisperMode", 0);
            _driver.SetMethod("SetFixedFanStatus", 1);
            _driver.SetMethod("SetStepFanStatus", 1);
            _driver.SetMethod("SetAutoFanStatus", 0);

            _driver.SetMethod("SetFixedFanSpeed", DutyTable.ToRegisterSpeed(cpu));
            _driver.SetMethod("SetGPUFanDuty", DutyTable.ToRegisterSpeed(gpu));

            AppliedCpuDuty = cpu;
            AppliedGpuDuty = gpu;
            CurrentMode = FanMode.FixedBoost;
            _autoApplied = false;
            _driver.Log($"State -> FixedBoost (CPU={cpu}%, GPU={gpu}%)");
        }

        private void EnterMaxTurbo()
        {
            // Убраны SetTurboMode и SetTppStatus, чтобы контроллер не залипал под нагрузкой
            _driver.SetMethod("SetAutoFanStatus", 0);
            _driver.SetMethod("SetWhisperMode", 0);
            _driver.SetMethod("SetFixedFanSpeed", 229);
            _driver.SetMethod("SetGPUFanDuty", 229);
            _driver.SetMethod("SetStepFanStatus", 1);
            _driver.SetMethod("SetFixedFanStatus", 1);

            AppliedCpuDuty = 100;
            AppliedGpuDuty = 100;
            CurrentMode = FanMode.MaxTurbo;
            _autoApplied = false;
            _driver.Log("State -> MaxTurbo (Direct 229 max speed, no TurboMode flag).");
        }

        private void ApplyPerFanDuty(byte cpu, byte gpu)
        {
            if (CurrentMode == FanMode.MaxTurbo) return;

            if (AppliedCpuDuty != cpu)
            {
                _driver.SetMethod("SetFixedFanSpeed", DutyTable.ToRegisterSpeed(cpu));
                AppliedCpuDuty = cpu;
            }
            if (AppliedGpuDuty != gpu)
            {
                _driver.SetMethod("SetGPUFanDuty", DutyTable.ToRegisterSpeed(gpu));
                AppliedGpuDuty = gpu;
            }
        }
    }
}