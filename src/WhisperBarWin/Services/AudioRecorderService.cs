using System.Diagnostics;
using System.IO;
using NAudio.Wave;

namespace WhisperBarWin.Services;

public sealed record MicrophoneDeviceInfo(int DeviceNumber, string Name)
{
    public override string ToString() => Name;
}

public sealed record AudioCaptureResult(
    float[] Samples,
    double DurationSeconds,
    float PeakRms,
    float AverageRms);

public sealed class AudioRecorderService : IDisposable
{
    public const int TargetSampleRate = 16000;
    public const int TargetBitsPerSample = 16;
    public const int TargetChannels = 1;

    private readonly object _syncLock = new();
    private WaveInEvent? _waveIn;
    private MemoryStream? _pcmBuffer;
    private Stopwatch? _durationWatch;
    private float _peakRms;
    private double _rmsSum;
    private int _rmsChunks;
    private bool _isRecording;
    private bool _isMicTesting;

    public bool IsRecording
    {
        get { lock (_syncLock) return _isRecording; }
    }

    public bool IsMicTesting
    {
        get { lock (_syncLock) return _isMicTesting; }
    }

    public event EventHandler<float>? AudioLevelChanged;

    public static IReadOnlyList<MicrophoneDeviceInfo> GetInputDevices()
    {
        var devices = new List<MicrophoneDeviceInfo>
        {
            new(-1, "Systemstandard-Mikrofon (Windows)")
        };

        var count = WaveInEvent.DeviceCount;
        for (var i = 0; i < count; i++)
        {
            try
            {
                var caps = WaveInEvent.GetCapabilities(i);
                devices.Add(new MicrophoneDeviceInfo(i, caps.ProductName.Trim()));
            }
            catch
            {
                devices.Add(new MicrophoneDeviceInfo(i, $"Mikrofon #{i + 1}"));
            }
        }

        return devices;
    }

    public static int ResolveDeviceIndex(int preferredIndex, string? preferredName)
    {
        var count = WaveInEvent.DeviceCount;
        if (count <= 0)
        {
            return -1;
        }

        if (!string.IsNullOrWhiteSpace(preferredName))
        {
            for (var i = 0; i < count; i++)
            {
                try
                {
                    var name = WaveInEvent.GetCapabilities(i).ProductName.Trim();
                    if (name.Equals(preferredName, StringComparison.OrdinalIgnoreCase))
                    {
                        return i;
                    }
                }
                catch
                {
                    // Ignorieren
                }
            }
        }

        if (preferredIndex >= 0 && preferredIndex < count)
        {
            return preferredIndex;
        }

        return 0; // Standard-Aufnahmegerät (WaveIn Mapper = 0 oder -1)
    }

    public void StartRecording(int deviceIndex, string? preferredName = null)
    {
        lock (_syncLock)
        {
            if (_isRecording)
            {
                return;
            }

            StopMicTestInternal();

            if (WaveInEvent.DeviceCount <= 0)
            {
                throw new InvalidOperationException("Es wurde kein Mikrofon gefunden. Bitte schließe ein Mikrofon an oder prüfe die Windows-Datenschutzeinstellungen.");
            }

            var resolved = deviceIndex < 0
                ? -1
                : ResolveDeviceIndex(deviceIndex, preferredName);

            _pcmBuffer = new MemoryStream(capacity: TargetSampleRate * 2 * 10);
            _peakRms = 0f;
            _rmsSum = 0;
            _rmsChunks = 0;
            _durationWatch = Stopwatch.StartNew();

            _waveIn = new WaveInEvent
            {
                DeviceNumber = resolved,
                WaveFormat = new WaveFormat(TargetSampleRate, TargetBitsPerSample, TargetChannels),
                BufferMilliseconds = 45
            };

            _waveIn.DataAvailable += OnRecordingDataAvailable;
            _waveIn.StartRecording();
            _isRecording = true;
        }
    }

    public AudioCaptureResult StopRecording()
    {
        byte[] rawBytes;
        double durationSeconds;
        float peakRms;
        float avgRms;

        lock (_syncLock)
        {
            if (!_isRecording)
            {
                return new AudioCaptureResult([], 0, 0, 0);
            }

            _isRecording = false;
            _durationWatch?.Stop();
            durationSeconds = _durationWatch?.Elapsed.TotalSeconds ?? 0;

            try
            {
                if (_waveIn is not null)
                {
                    _waveIn.DataAvailable -= OnRecordingDataAvailable;
                    _waveIn.StopRecording();
                    _waveIn.Dispose();
                    _waveIn = null;
                }
            }
            catch
            {
                _waveIn = null;
            }

            rawBytes = _pcmBuffer?.ToArray() ?? [];
            _pcmBuffer?.Dispose();
            _pcmBuffer = null;

            peakRms = _peakRms;
            avgRms = _rmsChunks > 0 ? (float)(_rmsSum / _rmsChunks) : 0f;
        }

        AudioLevelChanged?.Invoke(this, 0f);

        var samples = ConvertPcm16ToFloat32(rawBytes);
        var actualDuration = samples.Length / (double)TargetSampleRate;
        if (actualDuration > 0)
        {
            durationSeconds = actualDuration;
        }

        return new AudioCaptureResult(samples, durationSeconds, peakRms, avgRms);
    }

    public void CancelRecording()
    {
        lock (_syncLock)
        {
            if (!_isRecording)
            {
                return;
            }

            _isRecording = false;
            _durationWatch?.Stop();

            try
            {
                if (_waveIn is not null)
                {
                    _waveIn.DataAvailable -= OnRecordingDataAvailable;
                    _waveIn.StopRecording();
                    _waveIn.Dispose();
                    _waveIn = null;
                }
            }
            catch
            {
                _waveIn = null;
            }

            _pcmBuffer?.Dispose();
            _pcmBuffer = null;
        }

        AudioLevelChanged?.Invoke(this, 0f);
    }

    public void StartMicTest(int deviceIndex, string? preferredName = null)
    {
        lock (_syncLock)
        {
            if (_isRecording || _isMicTesting)
            {
                return;
            }

            if (WaveInEvent.DeviceCount <= 0)
            {
                throw new InvalidOperationException("Kein Mikrofon erkannt.");
            }

            var resolved = deviceIndex < 0
                ? -1
                : ResolveDeviceIndex(deviceIndex, preferredName);

            _waveIn = new WaveInEvent
            {
                DeviceNumber = resolved,
                WaveFormat = new WaveFormat(TargetSampleRate, TargetBitsPerSample, TargetChannels),
                BufferMilliseconds = 50
            };

            _waveIn.DataAvailable += OnMicTestDataAvailable;
            _waveIn.StartRecording();
            _isMicTesting = true;
        }
    }

    public void StopMicTest()
    {
        lock (_syncLock)
        {
            StopMicTestInternal();
        }

        AudioLevelChanged?.Invoke(this, 0f);
    }

    private void StopMicTestInternal()
    {
        if (!_isMicTesting)
        {
            return;
        }

        _isMicTesting = false;
        try
        {
            if (_waveIn is not null)
            {
                _waveIn.DataAvailable -= OnMicTestDataAvailable;
                _waveIn.StopRecording();
                _waveIn.Dispose();
                _waveIn = null;
            }
        }
        catch
        {
            _waveIn = null;
        }
    }

    private void OnRecordingDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (e.BytesRecorded <= 0)
        {
            return;
        }

        var rms = CalculateRmsPcm16(e.Buffer, e.BytesRecorded);
        lock (_syncLock)
        {
            if (!_isRecording || _pcmBuffer is null)
            {
                return;
            }

            _pcmBuffer.Write(e.Buffer, 0, e.BytesRecorded);
            if (rms > _peakRms)
            {
                _peakRms = rms;
            }

            _rmsSum += rms;
            _rmsChunks++;
        }

        AudioLevelChanged?.Invoke(this, rms);
    }

    private void OnMicTestDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (e.BytesRecorded <= 0)
        {
            return;
        }

        var rms = CalculateRmsPcm16(e.Buffer, e.BytesRecorded);
        AudioLevelChanged?.Invoke(this, rms);
    }

    public static float CalculateRmsPcm16(byte[] buffer, int bytesRecorded)
    {
        var sampleCount = bytesRecorded / 2;
        if (sampleCount <= 0)
        {
            return 0f;
        }

        double sumSquares = 0;
        for (var i = 0; i < bytesRecorded - 1; i += 2)
        {
            var sample = (short)(buffer[i] | (buffer[i + 1] << 8));
            var normalized = sample / 32768.0;
            sumSquares += normalized * normalized;
        }

        return (float)Math.Sqrt(sumSquares / sampleCount);
    }

    public static float[] ConvertPcm16ToFloat32(byte[] rawPcm16)
    {
        var sampleCount = rawPcm16.Length / 2;
        if (sampleCount == 0)
        {
            return [];
        }

        var samples = new float[sampleCount];
        for (var i = 0; i < sampleCount; i++)
        {
            var sample = (short)(rawPcm16[i * 2] | (rawPcm16[i * 2 + 1] << 8));
            samples[i] = sample / 32768f;
        }

        return samples;
    }

    public void Dispose()
    {
        CancelRecording();
        StopMicTest();
    }
}
