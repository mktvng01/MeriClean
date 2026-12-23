using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace MeriClean
{
    /// <summary>
    /// Rechecks one cleanup candidate immediately before recycling. Keeper streams
    /// deny writes and deletion for the lifetime of the guard. The selected stream
    /// denies writes but permits the Shell to move the file into the Recycle Bin.
    /// </summary>
    internal sealed class CleanupGuard : IDisposable
    {
        private readonly List<FileStream> streams = new List<FileStream>();
        private bool disposed;

        private CleanupGuard() { }

        public static CleanupGuard Acquire(FileSnapshot selected, IEnumerable<FileSnapshot> keepers)
        {
            return Acquire(selected, keepers, CancellationToken.None);
        }

        public static CleanupGuard Acquire(FileSnapshot selected, IEnumerable<FileSnapshot> keepers, CancellationToken cancellationToken)
        {
            if (selected == null) throw new ArgumentNullException("selected");
            cancellationToken.ThrowIfCancellationRequested();
            CleanupGuard guard = new CleanupGuard();
            try
            {
                if (ScanEngine.IsProtectedPath(selected.FullPath) || !ScanEngine.IsUnchanged(selected))
                    throw new IOException("File đã thay đổi hoặc thuộc thư mục được bảo vệ.");
                List<FileSnapshot> survivors = (keepers ?? Enumerable.Empty<FileSnapshot>())
                    .Where(f => f != null).GroupBy(f => f.FullPath, StringComparer.OrdinalIgnoreCase)
                    .Select(g => g.First()).OrderBy(f => f.FullPath, StringComparer.OrdinalIgnoreCase).ToList();
                foreach (FileSnapshot keeper in survivors)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (String.Equals(keeper.FullPath, selected.FullPath, StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Không được dọn bản đang được giữ lại.");
                    FileStream keeperStream = new FileStream(keeper.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                    guard.streams.Add(keeperStream);
                    if (!ScanEngine.MatchesHandle(keeper, keeperStream.SafeFileHandle) || !ScanEngine.IsUnchanged(keeper))
                        throw new IOException("Bản giữ lại đã thay đổi hoặc không còn ở vị trí đã quét.");
                }
                cancellationToken.ThrowIfCancellationRequested();
                FileStream selectedStream = new FileStream(selected.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                guard.streams.Add(selectedStream);
                if (!ScanEngine.MatchesHandle(selected, selectedStream.SafeFileHandle) || !ScanEngine.IsUnchanged(selected))
                    throw new IOException("File đã thay đổi trong lúc chuẩn bị dọn.");
                foreach (FileSnapshot keeper in survivors)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!ScanEngine.ContentsEqual(selected, keeper, cancellationToken))
                        throw new IOException("Nội dung file không còn trùng với bản đang giữ lại.");
                }
                cancellationToken.ThrowIfCancellationRequested();
                if (!ScanEngine.MatchesHandle(selected, selectedStream.SafeFileHandle) || !ScanEngine.IsUnchanged(selected))
                    throw new IOException("File vừa thay đổi; đã bỏ qua để bảo vệ dữ liệu.");
                return guard;
            }
            catch
            {
                guard.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            for (int i = streams.Count - 1; i >= 0; i--) streams[i].Dispose();
            streams.Clear();
        }
    }
}
