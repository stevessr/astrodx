#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace AstroDX.Runtime.Content
{
    /// <summary>Reads the APK's known StreamingAssets bundle, then imports it off the main thread.</summary>
    public static class DebugContentDelivery
    {
        public static IEnumerator Install(string source, string contentRoot, Action<string> onWarning)
        {
            var book = new DebugSeedBook(contentRoot);
            if (book.IsInstalled) yield break;
            bool isUrl = source.IndexOf("://", StringComparison.Ordinal) >= 0;
            if (!isUrl && !File.Exists(source)) yield break; // Optional in ordinary Editor/GUI builds.

            string directory = Path.Combine(contentRoot, ".debug-download-" + Guid.NewGuid().ToString("N"));
            string archive = Path.Combine(directory, DebugBundle.PackageName);
            UnityWebRequest request = null;
            string setupError = null;
            try
            {
                Directory.CreateDirectory(directory);
                string url = isUrl ? source : new Uri(Path.GetFullPath(source)).AbsoluteUri;
                request = new UnityWebRequest(url, "GET", new DownloadHandlerFile(archive), null);
                request.timeout = 30;
            }
            catch (Exception error)
            {
                setupError = error.Message;
            }

            try
            {
                if (setupError != null)
                {
                    onWarning?.Invoke("Debug bundle preparation failed: " + setupError);
                    yield break;
                }

                UnityWebRequestAsyncOperation download = null;
                try { download = request.SendWebRequest(); }
                catch (Exception error) { setupError = error.Message; }
                if (setupError != null)
                {
                    onWarning?.Invoke("Debug bundle request failed: " + setupError);
                    yield break;
                }
                while (!download.isDone) yield return null;
                if (request.result != UnityWebRequest.Result.Success)
                {
                    if (request.responseCode != 404)
                        onWarning?.Invoke("Debug bundle download failed: " + request.error);
                    yield break;
                }

                Task<bool> install = Task.Run(() => book.Install(archive));
                while (!install.IsCompleted) yield return null;
                if (install.IsFaulted)
                    onWarning?.Invoke("Debug bundle import failed: " + install.Exception.GetBaseException().Message);
                else if (install.Result)
                    Debug.Log("[AstroDX] Installed CC0 practice content (LICENSE.md in each song folder).");
            }
            finally
            {
                request?.Dispose();
                try
                {
                    if (Directory.Exists(directory)) Directory.Delete(directory, true);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    onWarning?.Invoke("Debug download cleanup failed: " + error.Message);
                }
            }
        }
    }
}
#endif
