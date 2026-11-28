using System;
using System.IO;

namespace AstroDX.Runtime
{
    /// <summary>
    ///     Raised when a user song folder cannot be read as a simai song.
    ///     <para>
    ///         Messages always name the offending directory (and, for charts, the difficulty and the simai
    ///         line/character position) so the content browser can show a real error instead of silently
    ///         substituting dummy data.
    ///     </para>
    ///     <para>
    ///         Derives from <see cref="IOException" /> on purpose: every failure describes an external folder
    ///         that could not be read into the song model, so library scanners and importers that already
    ///         handle file errors report a broken song folder as a diagnostic instead of aborting the scan.
    ///     </para>
    /// </summary>
    public sealed class MaidataException : IOException
    {
        public MaidataException(string message) : base(message)
        {
        }

        public MaidataException(string message, Exception innerException) : base(message, innerException)
        {
        }

        /// <summary>
        ///     The simai source line of a syntax error, or 0 when the failure is not a syntax error.
        /// </summary>
        public int Line { get; set; }

        /// <summary>
        ///     The simai source character of a syntax error, or 0 when the failure is not a syntax error.
        /// </summary>
        public int Character { get; set; }
    }
}
