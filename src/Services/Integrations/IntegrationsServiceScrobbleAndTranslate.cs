using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

static partial class IntegrationsService
{
    // ---- Last.fm Scrobbling (1:1 with ScrobbleManager.kt) ----
    public static void ScrobbleTrack(Track t)
    {
        if (!LastFmEnabled || t == null || string.IsNullOrEmpty(LastFmApiKey) || string.IsNullOrEmpty(LastFmSharedSecret) || string.IsNullOrEmpty(LastFmSessionKey))
            return;

        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                string ts = ((long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds).ToString();
                SortedDictionary<string, string> p = new SortedDictionary<string, string>(StringComparer.Ordinal);
                p["api_key"] = LastFmApiKey;
                p["artist"] = t.ArtistShown ?? "";
                p["method"] = "track.scrobble";
                p["sk"] = LastFmSessionKey;
                p["timestamp"] = ts;
                p["track"] = t.Title ?? "";

                StringBuilder sigRaw = new StringBuilder();
                StringBuilder postBody = new StringBuilder();
                foreach (KeyValuePair<string, string> kv in p)
                {
                    sigRaw.Append(kv.Key).Append(kv.Value);
                    if (postBody.Length > 0) postBody.Append('&');
                    postBody.Append(Uri.EscapeDataString(kv.Key)).Append('=').Append(Uri.EscapeDataString(kv.Value));
                }
                sigRaw.Append(LastFmSharedSecret);

                string apiSig;
                using (MD5 md5 = MD5.Create())
                {
                    byte[] h = md5.ComputeHash(Encoding.UTF8.GetBytes(sigRaw.ToString()));
                    StringBuilder hs = new StringBuilder();
                    foreach (byte b in h) hs.Append(b.ToString("x2"));
                    apiSig = hs.ToString();
                }
                postBody.Append("&api_sig=").Append(apiSig).Append("&format=json");

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create("https://ws.audioscrobbler.com/2.0/");
                req.Method = "POST";
                req.ContentType = "application/x-www-form-urlencoded";
                req.Timeout = 7000;
                byte[] bytes = Encoding.UTF8.GetBytes(postBody.ToString());
                req.ContentLength = bytes.Length;
                using (Stream s = req.GetRequestStream()) s.Write(bytes, 0, bytes.Length);
                using (WebResponse r = req.GetResponse()) { }
            }
            catch { }
        });
    }

    // ---- Lyrics Translation (Google GTX + OpenRouter AI support) ----
    public static void TranslateLyricsAsync(List<LyricLine> lines, string targetLang, Action onUpdated)
    {
        if (lines == null || lines.Count == 0) return;
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                StringBuilder batch = new StringBuilder();
                List<int> indices = new List<int>();
                for (int i = 0; i < lines.Count; i++)
                {
                    string txt = (lines[i].Text ?? "").Trim();
                    if (txt.Length == 0 || txt == "\u266A") continue;
                    indices.Add(i);
                    batch.Append(txt.Replace("\n", " ")).Append('\n');
                    if (indices.Count >= 25 || i == lines.Count - 1)
                    {
                        TranslateBatch(lines, indices, batch.ToString(), targetLang);
                        indices.Clear();
                        batch.Length = 0;
                        if (onUpdated != null) onUpdated();
                    }
                }
                if (indices.Count > 0)
                {
                    TranslateBatch(lines, indices, batch.ToString(), targetLang);
                    if (onUpdated != null) onUpdated();
                }
            }
            catch { }
        });
    }

    public static void TestAiConnectionAsync(string apiUrl, string apiKey, string model, Action<bool, string> onDone)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            Stopwatch sw = Stopwatch.StartNew();
            try
            {
                string ep = string.IsNullOrWhiteSpace(apiUrl) ? "https://openrouter.ai/api/v1/chat/completions" : apiUrl.Trim();
                string key = (apiKey ?? "").Trim();
                if (key.Length == 0) { if (onDone != null) onDone(false, "API key is required"); return; }
                string mod = string.IsNullOrWhiteSpace(model) ? "google/gemini-2.5-flash" : model.Trim();

                JavaScriptSerializer js = new JavaScriptSerializer();
                Dictionary<string, object> msg = new Dictionary<string, object>();
                msg["role"] = "user";
                msg["content"] = "Reply with OK";
                Dictionary<string, object> body = new Dictionary<string, object>();
                body["model"] = mod;
                body["max_tokens"] = 8;
                body["messages"] = new object[] { msg };

                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(ep);
                rq.Method = "POST";
                rq.Timeout = 12000;
                rq.ContentType = "application/json; charset=utf-8";
                rq.Headers["Authorization"] = "Bearer " + key;
                byte[] bytes = Encoding.UTF8.GetBytes(js.Serialize(body));
                using (Stream rs = rq.GetRequestStream()) rs.Write(bytes, 0, bytes.Length);
                using (HttpWebResponse resp = (HttpWebResponse)rq.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    sr.ReadToEnd();
                if (onDone != null) onDone(true, "Connected (" + sw.ElapsedMilliseconds + " ms)");
            }
            catch (Exception ex)
            {
                if (onDone != null) onDone(false, "Failed: " + ex.Message);
            }
        });
    }

    private static bool TryTranslateBatchAi(List<LyricLine> lines, List<int> indices, string joinedText, string targetLang)
    {
        try
        {
            string ep = string.IsNullOrWhiteSpace(AiApiUrl) ? "https://openrouter.ai/api/v1/chat/completions" : AiApiUrl.Trim();
            string key = (OpenRouterApiKey ?? "").Trim();
            if (key.Length == 0) return false;
            string mod = string.IsNullOrWhiteSpace(OpenRouterModel) ? "google/gemini-2.5-flash" : OpenRouterModel.Trim();

            JavaScriptSerializer js = new JavaScriptSerializer();
            Dictionary<string, object> sys = new Dictionary<string, object>();
            sys["role"] = "system";
            sys["content"] = "Translate each numbered lyric line naturally into language code '" + targetLang + "'. Output ONLY the same number of lines matching 1-to-1, with no explanations.";
            Dictionary<string, object> usr = new Dictionary<string, object>();
            usr["role"] = "user";
            usr["content"] = joinedText;
            Dictionary<string, object> body = new Dictionary<string, object>();
            body["model"] = mod;
            body["messages"] = new object[] { sys, usr };

            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(ep);
            rq.Method = "POST";
            rq.Timeout = 15000;
            rq.ContentType = "application/json; charset=utf-8";
            rq.Headers["Authorization"] = "Bearer " + key;
            byte[] bytes = Encoding.UTF8.GetBytes(js.Serialize(body));
            using (Stream rs = rq.GetRequestStream()) rs.Write(bytes, 0, bytes.Length);
            string respText;
            using (HttpWebResponse resp = (HttpWebResponse)rq.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                respText = sr.ReadToEnd();

            Dictionary<string, object> root = js.DeserializeObject(respText) as Dictionary<string, object>;
            object[] choices = root != null && root.ContainsKey("choices") ? root["choices"] as object[] : null;
            if (choices == null || choices.Length == 0) return false;
            Dictionary<string, object> c0 = choices[0] as Dictionary<string, object>;
            Dictionary<string, object> msg = c0 != null && c0.ContainsKey("message") ? c0["message"] as Dictionary<string, object> : null;
            string content = msg != null && msg.ContainsKey("content") ? Convert.ToString(msg["content"]) : null;
            if (string.IsNullOrWhiteSpace(content)) return false;

            string[] transLines = content.Replace("\r", "").Trim('\n').Split('\n');
            if (transLines.Length == 0) return false;
            for (int k = 0; k < indices.Count && k < transLines.Length; k++)
            {
                string tr = transLines[k].Trim();
                int idx = indices[k];
                if (!string.IsNullOrEmpty(tr) && !string.Equals(tr, lines[idx].Text.Trim(), StringComparison.OrdinalIgnoreCase))
                    lines[idx].Trans = tr;
            }
            return true;
        }
        catch { return false; }
    }

    private static void TranslateBatch(List<LyricLine> lines, List<int> indices, string joinedText, string targetLang)
    {
        if (AiTranslateEnabled && !string.IsNullOrWhiteSpace(OpenRouterApiKey))
        {
            if (TryTranslateBatchAi(lines, indices, joinedText, targetLang))
                return;
        }
        try
        {
            string url = "https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl=" +
                         Uri.EscapeDataString(targetLang) + "&dt=t&q=" + Uri.EscapeDataString(joinedText);
            HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(url);
            rq.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36";
            rq.Timeout = 8000;
            string body;
            using (WebResponse rs = rq.GetResponse())
            using (StreamReader sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
                body = sr.ReadToEnd();

            JavaScriptSerializer js = new JavaScriptSerializer();
            IList root = js.DeserializeObject(body) as IList;
            if (root == null || root.Count == 0) return;
            IList segs = root[0] as IList;
            if (segs == null) return;

            StringBuilder fullTranslated = new StringBuilder();
            foreach (object o in segs)
            {
                IList sa = o as IList;
                if (sa != null && sa.Count > 0 && sa[0] is string)
                    fullTranslated.Append((string)sa[0]);
            }

            string[] transLines = fullTranslated.ToString().Replace("\r", "").Split('\n');
            for (int k = 0; k < indices.Count && k < transLines.Length; k++)
            {
                string tr = transLines[k].Trim();
                int idx = indices[k];
                if (!string.IsNullOrEmpty(tr) && !string.Equals(tr, lines[idx].Text.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    lines[idx].Trans = tr;
                }
            }
        }
        catch { }
    }
}
