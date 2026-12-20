using System;
using System.IO;
using System.Text;

namespace DefaultNamespace.Managers
{
	/// <summary>
	/// File writer behind PlayModeTrace. Kept free of Unity APIs so its file behavior is
	/// EditMode-testable. Writes are synchronous and flushed per line so a crash cannot
	/// lose the events leading up to it.
	/// </summary>
	public sealed class PlayModeTraceWriter : IDisposable
	{
		private readonly object _gate = new object();
		private StreamWriter _traceWriter;
		private StreamWriter _errorsWriter;
		private bool _disposed;
		private bool _ioFailed;
		private int _errorCount;

		public string DirectoryPath { get; private set; }
		public string TracePath { get { return Path.Combine(DirectoryPath, "trace.log"); } }
		public string ErrorsPath { get { return Path.Combine(DirectoryPath, "errors.txt"); } }
		public Exception LastError { get; private set; }

		public bool IsOpen
		{
			get
			{
				lock (_gate)
				{
					return !_disposed && !_ioFailed && _traceWriter != null;
				}
			}
		}

		public int ErrorCount
		{
			get
			{
				lock (_gate)
				{
					return _errorCount;
				}
			}
		}

		public PlayModeTraceWriter(string directoryPath, string headerLine = null)
		{
			if (string.IsNullOrEmpty(directoryPath)) throw new ArgumentException("A session directory is required.", nameof(directoryPath));

			DirectoryPath = Path.GetFullPath(directoryPath);
			Directory.CreateDirectory(DirectoryPath);
			_traceWriter = OpenWriter(TracePath);
			try
			{
				_errorsWriter = OpenWriter(ErrorsPath);
				if (!string.IsNullOrEmpty(headerLine)) _traceWriter.WriteLine(headerLine);
			}
			catch
			{
				_traceWriter.Dispose();
				_traceWriter = null;
				throw;
			}
		}

		private static StreamWriter OpenWriter(string path)
		{
			var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
			return new StreamWriter(stream, new UTF8Encoding(false))
			{
				AutoFlush = true,
				NewLine = "\r\n"
			};
		}

		/// <summary>Appends one logically complete event line; prefix already carries the frame context.</summary>
		public void WriteEvent(string prefix, string eventName, string fields = null)
		{
			lock (_gate)
			{
				if (_disposed || _ioFailed || _traceWriter == null) return;
				try
				{
					string line = (prefix ?? string.Empty) + (eventName ?? "event");
					if (!string.IsNullOrEmpty(fields)) line += " " + fields;
					_traceWriter.WriteLine(line);
				}
				catch (Exception ex)
				{
					MarkFailed(ex);
				}
			}
		}

		/// <summary>
		/// Appends the unabridged error message and stack to errors.txt. Returns the 1-based
		/// error index used by trace.log, or 0 when the files are no longer writable.
		/// </summary>
		public int WriteError(DateTimeOffset timestamp, int frame, string type, string message, string stackTrace)
		{
			lock (_gate)
			{
				if (_disposed || _ioFailed || _errorsWriter == null) return 0;
				_errorCount++;
				int index = _errorCount;
				try
				{
					_errorsWriter.WriteLine("--- error #" + index + " | " + timestamp.ToString("o", System.Globalization.CultureInfo.InvariantCulture)
						+ " | frame=" + frame + " | type=" + (type ?? string.Empty) + " ---");
					if (!string.IsNullOrEmpty(message)) _errorsWriter.WriteLine(message);
					if (!string.IsNullOrEmpty(stackTrace)) _errorsWriter.WriteLine(stackTrace);
					_errorsWriter.WriteLine();
					return index;
				}
				catch (Exception ex)
				{
					MarkFailed(ex);
					return 0;
				}
			}
		}

		private void MarkFailed(Exception ex)
		{
			_ioFailed = true;
			LastError = ex;
		}

		/// <summary>Best-effort retention: only removes old timestamped Play_* session folders.</summary>
		public static int PruneOldSessions(string rootDirectory, int keep)
		{
			if (string.IsNullOrEmpty(rootDirectory) || keep < 1) return 0;
			try
			{
				if (!Directory.Exists(rootDirectory)) return 0;
				string[] directories = Directory.GetDirectories(rootDirectory, "Play_*");
				Array.Sort(directories, StringComparer.Ordinal);
				int toRemove = directories.Length - keep;
				int removed = 0;
				for (int i = 0; i < toRemove; i++)
				{
					try
					{
						Directory.Delete(directories[i], true);
						removed++;
					}
					catch
					{
						// A locked old folder must never prevent the current session from starting.
					}
				}
				return removed;
			}
			catch
			{
				return 0;
			}
		}

		public void Dispose()
		{
			lock (_gate)
			{
				if (_disposed) return;
				_disposed = true;
				DisposeQuietly(_traceWriter);
				DisposeQuietly(_errorsWriter);
				_traceWriter = null;
				_errorsWriter = null;
			}
		}

		private void DisposeQuietly(StreamWriter writer)
		{
			if (writer == null) return;
			try
			{
				writer.Dispose();
			}
			catch (Exception ex)
			{
				if (LastError == null) LastError = ex;
			}
		}
	}
}
