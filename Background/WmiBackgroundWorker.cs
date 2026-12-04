using System;
using System.Threading;
using FanControl.GigabyteWMI.Core;
using FanControl.GigabyteWMI.Hardware;
using FanControl.GigabyteWMI.StateMachine;

namespace FanControl.GigabyteWMI.Background
{
    public class WmiBackgroundWorker
    {
        private readonly IGigabyteWmiDriver _driver;
        private readonly IFanStateMachine _stateMachine;
        private readonly AutoResetEvent _applySignal = new AutoResetEvent(false);
        private readonly int _pollIntervalMs;
        private Thread? _thread;
        private volatile bool _running = true;

        private volatile TelemetrySnapshot _latestTelemetry = TelemetrySnapshot.Default;

        private readonly object _targetLock = new object();
        private byte _pendingCpuDuty = FanTarget.Unset;
        private byte _pendingGpuDuty = FanTarget.Unset;
        private bool _pendingReset = false;

        private DateTime _lastHeartbeatTime = DateTime.MinValue;
        private int _logThrottleCounter = 0;
        
        // Watchdog: время последней активности от FanControl
        private DateTime _lastCommandTime = DateTime.UtcNow;

        public FanMode CurrentMode => _stateMachine.CurrentMode;
        public uint LatestCpuRpm => _latestTelemetry.CpuRpm;
        public uint LatestGpuRpm => _latestTelemetry.GpuRpm;
        public uint LatestCpuTemp => _latestTelemetry.CpuTemp;
        public uint LatestGpuTemp => _latestTelemetry.GpuTemp;

        public WmiBackgroundWorker(IGigabyteWmiDriver driver, IFanStateMachine? stateMachine = null, int pollIntervalMs = 350)
        {
            _driver = driver;
            _stateMachine = stateMachine ?? new FanStateMachine(driver);
            _pollIntervalMs = pollIntervalMs;
        }

        public void Start()
        {
            _running = true;
            _thread = new Thread(WorkerLoop)
            {
                IsBackground = true,
                Name = "GigabyteWMI_Worker",
                Priority = ThreadPriority.Highest
            };
            _thread.Start();
        }

        public void Stop()
        {
            _running = false;
            _applySignal.Set();
            try { _thread?.Join(2000); } catch { }
        }

        // Сообщаем воркеру, что FanControl жив и работает
        public void Ping()
        {
            _lastCommandTime = DateTime.UtcNow;
        }

        public void SetTargetDuty(float value, bool isGpu)
        {
            byte duty = (byte)Math.Max(0, Math.Min(100, Math.Round(value)));
            lock (_targetLock)
            {
                if (isGpu) _pendingGpuDuty = duty;
                else       _pendingCpuDuty = duty;
                _pendingReset = false;
            }
            _lastCommandTime = DateTime.UtcNow;
            _applySignal.Set();
        }

        public void RequestResetToAuto(bool isGpu = false)
        {
            lock (_targetLock)
            {
                if (isGpu) _pendingGpuDuty = FanTarget.Unset;
                else       _pendingCpuDuty = FanTarget.Unset;

                if (_pendingCpuDuty == FanTarget.Unset && _pendingGpuDuty == FanTarget.Unset)
                    _pendingReset = true;
            }
            _lastCommandTime = DateTime.UtcNow;
            _applySignal.Set();
        }

        // Фикс: WMI на прошивке FB13 путает байты местами (High/Low swap)
        private static uint SwapRpmBytes(uint value)
        {
            return ((value & 0xFF) << 8) | ((value >> 8) & 0xFF);
        }

        public void ProcessSingleTick()
        {
            if (!_driver.EnsureConnected())
                return;

            DateTime now = DateTime.UtcNow;

            // Watchdog: Если FanControl не шлет команды 60 секунд, возвращаем Auto
            if ((now - _lastCommandTime).TotalSeconds > 60 && _stateMachine.CurrentMode != FanMode.Auto)
            {
                lock (_targetLock)
                {
                    _pendingCpuDuty = FanTarget.Unset;
                    _pendingGpuDuty = FanTarget.Unset;
                    _pendingReset = true;
                }
                _driver.Log("Watchdog: No commands from FanControl for 60s. Restoring Auto.");
                _lastCommandTime = now;
            }

            // 1. Extract target snapshot
            FanTarget target;
            lock (_targetLock)
            {
                target = new FanTarget(_pendingCpuDuty, _pendingGpuDuty, _pendingReset);
            }

            // 2. Dispatch Target to State Machine
            _stateMachine.ProcessTarget(target);

            // 3. Heartbeat check (every 2.5 seconds)
            if ((now - _lastHeartbeatTime).TotalMilliseconds >= 2500)
            {
                _stateMachine.Heartbeat();
                _lastHeartbeatTime = now;
            }

            // 4. Poll Hardware Telemetry
            uint rawRpm1 = _driver.GetMethod("getRpm1");
            uint rawRpm2 = _driver.GetMethod("getRpm2");
            uint ct = _driver.GetMethod("getCpuTemp");
            uint gt = _driver.GetMethod("getGpuTemp1");

            // Применяем фикс байтов
            uint rpm1 = SwapRpmBytes(rawRpm1);
            uint rpm2 = SwapRpmBytes(rawRpm2);

            // ВАЖНО: На прошивке FB13 каналы перепутаны местами!
            // getRpm1 (rpm1) - это физически GPU
            // getRpm2 (rpm2) - это физически CPU
            uint actualCpuRpm = rpm2;
            uint actualGpuRpm = rpm1;

            uint lastCt = _latestTelemetry.CpuTemp;
            uint lastGt = _latestTelemetry.GpuTemp;

            _latestTelemetry = new TelemetrySnapshot(
                actualCpuRpm,
                actualGpuRpm,
                ct > 0 ? ct : lastCt,
                gt > 0 ? gt : lastGt,
                now
            );
        }

        private void WorkerLoop()
        {
            while (_running)
            {
                _applySignal.WaitOne(_pollIntervalMs);
                if (!_running) break;

                try
                {
                    ProcessSingleTick();

                    if (++_logThrottleCounter >= 4)
                    {
                        _logThrottleCounter = 0;
                        _driver.Log($"Telemetry -> CPU: {LatestCpuRpm} RPM ({LatestCpuTemp}C) | " +
                                    $"GPU: {LatestGpuRpm} RPM ({LatestGpuTemp}C) | Mode: {_stateMachine.CurrentMode}");
                    }
                }
                catch (Exception ex)
                {
                    _driver.Log("WorkerLoop exception: " + ex.Message);
                }
            }
        }
    }
}
