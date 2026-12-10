namespace DockYarp.App.ReverseProxy;

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

/// <summary>Read-only pass-through stream that records whether any byte was read from the inner stream.</summary>
/// <remarks>
/// Lets <see cref="ConnectFailoverMiddleware"/> prove a request body is still intact before replaying the request,
/// instead of assuming the forwarder never touched it.
/// </remarks>
/// <param name="inner">The request body stream being wrapped.</param>
public sealed class ReadTrackingStream(Stream inner) : Stream
{
    /// <summary>Gets a value indicating whether at least one byte has been read.</summary>
    public bool HasRead { get; private set; }

    /// <inheritdoc/>
    public override bool CanRead => inner.CanRead;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => Track(inner.Read(buffer, offset, count));

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer) => Track(inner.Read(buffer));

    /// <inheritdoc/>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        Track(await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false));

    /// <inheritdoc/>
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <inheritdoc/>
    public override void Flush()
    {
        // Read-only stream: nothing to flush.
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    private int Track(int read)
    {
        if (read > 0)
        {
            HasRead = true;
        }

        return read;
    }
}
