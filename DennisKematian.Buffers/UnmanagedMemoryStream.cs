using System.Runtime.CompilerServices;

namespace DennisKematian.Buffers;

public sealed unsafe class UnmanagedMemoryStream : Stream
{
    private readonly int _capacity;
    private readonly UnmanagedMemory<byte> _memory;
    private long _length;
    private long _position;

    public UnmanagedMemoryStream(int capacity)
    {
        _capacity = capacity;
        _memory = MemoryAllocator.Allocate<byte>(capacity);
    }

    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => true;

    // ReSharper disable once ConvertToAutoPropertyWithPrivateSetter
    public override long Length => _length;

    public override long Position
    {
        get => _position;
        set
        {
            if (value < 0 || value > _length)
                throw new ArgumentOutOfRangeException(nameof(value), "Value is out of range");

            _position = value;
        }
    }

    public Memory<byte> GetBuffer()
    {
        return _memory.Memory;
    }

    public override void Flush()
    {
        // NO-OP, always flushed
    }

    public override Task FlushAsync(CancellationToken cancellationToken)
    {
        return cancellationToken.IsCancellationRequested ? Task.FromCanceled(cancellationToken) : Task.CompletedTask;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override int Read(byte[] buffer, int offset, int count)
    {
        return Read(buffer.AsSpan(offset, count));
    }

    public override int Read(Span<byte> buffer)
    {
        int length = checked((int)Math.Min(buffer.Length, _length - _position));

        switch (length)
        {
            case <= 0:
                return 0;
            case <= 64:
            {
                for (int i = 0; i < length; i++)
                    buffer[i] = _memory[_position + i];
                break;
            }
            default:
                Unsafe.CopyBlock(ref buffer[0], in _memory[_position], (uint)length);
                break;
        }

        _position += length;
        return length;
    }

    public override int ReadByte()
    {
        return _position >= _length ? -1 : _memory[_position++];
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<int>(cancellationToken);

        try
        {
            int bytesRead = Read(buffer, offset, count);
            return Task.FromResult(bytesRead);
        }
        catch (Exception ex)
        {
            return Task.FromException<int>(ex);
        }
    }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
            return ValueTask.FromCanceled<int>(cancellationToken);

        try
        {
            using var handle = buffer.Pin();
            var span = new Span<byte>(handle.Pointer, buffer.Length);
            return ValueTask.FromResult(Read(span));
        }
        catch (Exception ex)
        {
            return ValueTask.FromException<int>(ex);
        }
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        return origin switch
        {
            SeekOrigin.Begin => Position = offset,
            SeekOrigin.Current => Position += offset,
            SeekOrigin.End => Position = _length + offset,
            _ => throw new ArgumentException("Invalid origin value", nameof(origin))
        };
    }

    public override void SetLength(long value)
    {
        if (value < 0 || value > _capacity)
            throw new ArgumentOutOfRangeException(nameof(value), "Value is out of range");

        _length = value;
        if (_position > _length)
            _position = _length;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override void Write(byte[] buffer, int offset, int count)
    {
        Write(buffer.AsSpan(offset, count));
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (_position + buffer.Length > _capacity)
            throw new InvalidOperationException("Stream is full");

        switch (buffer.Length)
        {
            case 0: return;
            case <= 64:
                for (int i = 0; i < buffer.Length; i++)
                    _memory[_position + i] = buffer[i];
                break;
            default:
                Unsafe.CopyBlock(ref _memory[_position], in buffer[0], (uint)buffer.Length);
                break;
        }

        _position += buffer.Length;
        if (_position > _length)
            _length = _position;
    }

    public override void WriteByte(byte value)
    {
        if (_position >= _capacity)
            throw new InvalidOperationException("Stream is full");

        _memory[_position++] = value;
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled(cancellationToken);

        try
        {
            Write(buffer, offset, count);
            return Task.CompletedTask;
        }
        catch (Exception ex)
        {
            return Task.FromException(ex);
        }
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
            return ValueTask.FromCanceled(cancellationToken);

        try
        {
            Write(buffer.Span);
            return ValueTask.CompletedTask;
        }
        catch (Exception ex)
        {
            return ValueTask.FromException(ex);
        }
    }
}