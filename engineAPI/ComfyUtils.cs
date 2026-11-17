using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Path = System.IO.Path;
using UtilsNS;
using System.Windows.Media.Imaging;
using System.Globalization;
using System.Net.Http;
using System.Text.RegularExpressions;

namespace scripthea.engineAPI
{
    public class ServerMonitor
    {
        private readonly HttpClient _client;
        private readonly string _url;
        public bool? isServerAwake { get; private set; }

        public event Action ChangeAwakeness;

        public ServerMonitor(string url)
        {
            _client = new HttpClient();
            _url = url;
            isServerAwake = null;
        }
        public void StartMonitoring()
        {
            Task.Run(async () =>
            {
                while (true)
                {
                    bool? prevSrvAwake = isServerAwake;
                    try
                    {
                        var response = await _client.GetAsync(_url);
                        isServerAwake = response.IsSuccessStatusCode;
                    }
                    catch (Exception)
                    {
                        isServerAwake = false;
                    }
                    if (prevSrvAwake != isServerAwake) ChangeAwakeness?.Invoke();
                    // Sleep for 5 seconds before the next check.
                    await Task.Delay(TimeSpan.FromSeconds(5));
                }
            });
        }
    }
    public static class cUtils // comfyUI utils
    {
        public static (bool, string) IsValidJson(string jsonString)
        {
            try
            {
                JToken.Parse(jsonString); // This will throw an exception if the JSON is invalid.
                return (true, "OK") ;
            }
            catch (JsonReaderException e)
            {
                return (false, e.Message);
            }
        }
        public enum prmKind { positive, negative, width, height, seed, steps, cfg, sampler_name, scheduler, model, denoise }
        public static Dictionary<prmKind, Type> prmTypes = new Dictionary<prmKind, Type>()
            { { prmKind.positive, typeof(string) }, { prmKind.negative, typeof(string) }, { prmKind.width, typeof(int) }, { prmKind.height, typeof(int) }, {prmKind.seed, typeof(long) }, {prmKind.steps, typeof(int) }, {prmKind.cfg, typeof(double) }, {prmKind.sampler_name, typeof(string) }, {prmKind.scheduler, typeof(string) },  {prmKind.model, typeof(string) }, {prmKind.denoise, typeof(double) }  };
        public static string actualWorkflow(string template, Dictionary<string, object> cParams)
        {
            try
            {
                string tmpl = Path.Combine(Utils.configPath, "comfy-templates", template);
                if (!File.Exists(tmpl)) tmpl = Path.Combine(Utils.configPath, "comfy-templates", "default_workflow.cftm"); // fall back way
                if (!File.Exists(tmpl)) { Console.WriteLine("Error: no file <" + tmpl + ">"); return ""; }

                List<string> wf = actualWorkflowList(new List<string>(Utils.readList(tmpl, true)), cParams);
                if (wf is null) { Console.WriteLine("Error: in workflow template"); return ""; }
                //Utils.writeList(Path.ChangeExtension(tmpl, ".json"), wf);
                return Convert.ToString(String.Join("\n", wf.ToArray())); //File.ReadAllText(Path.Combine(Utils.configPath,Path.ChangeExtension(template, ".json"))); 
            }
            catch (System.NullReferenceException e) { return "Error[3642]: wrong parameter(s)"; }
        }
        public static List<string> actualWorkflowList(List<string> workflow, Dictionary<string, object> fcts)
        {
            Dictionary<string, object> wfcts = new Dictionary<string, object>();
            foreach(var item in fcts)
            {
                if (item.Key.Equals("prompt")) wfcts.Add("positive", item.Value);
                else wfcts.Add(item.Key, item.Value);
            }
            List<string> ls = new List<string>();
            foreach (string line in workflow)
            {
                string ss = Utils.skimRem(line, true);
                if (ss.Contains("$$")) { ls.Add(ss); continue; }
                foreach (var fct in wfcts)
                {
                    string fctName = '$' + fct.Key + '$';
                    if (!ss.Contains(fctName)) continue;
                    string st = (fct.Value is string) ? '\"' + Convert.ToString(fct.Value) + '\"' : Convert.ToString(fct.Value);
                    ss = ss.Replace(fctName, st);
                }
                if (ss.Contains("$$")) continue;
                if (ss.Contains('$'))
                {
                    Utils.TimedMessageBox("Missing parameter in " + line, "Error", 3500); return null;
                }
                ls.Add(ss);
            }
            return ls;
        }
        // after JObject historyOut = await clue.SendGet<JObject>($"http://{clue.serverAddress}/history", CancellationToken.None);
        public static Dictionary<string, object> ExtractLastUsedPrms(JObject historyOut)
        {
            Dictionary<string, object> prms = new Dictionary<string, object>();
            return prms;
        }
        public static string RemoveSpecialChars(string txt, bool extend = false) // if true, the result will include new line and brackets
        {
            string extra = extend ? @"\r\n()[]{}" : ""; 
            string cleaned = Regex.Replace(txt, @"[^a-zA-Z0-9,;:"+extra+"]+", " ");
            return Regex.Replace(cleaned, @"\s+", " ").Trim();
        }
    }
    public static class ComfyOutputParser
    {
        public static (string promptId, string filename, long seed, string subfolder, bool success) DeconOut(JObject historyOut)
        {
            const long SeedNotFound = -1;

            if (historyOut == null)
            {
                return (string.Empty, string.Empty, SeedNotFound, string.Empty, false);
            }
            try
            {
                string promptId;
                JObject historyEntry = GetHistoryEntry(historyOut, out promptId);
                if (historyEntry == null)
                {
                    return (promptId, string.Empty, SeedNotFound, string.Empty, false);
                }
                JObject imageInfo;
                string outputNodeId;

                if (!TryGetFirstOutputImage(historyEntry, out imageInfo, out outputNodeId))
                {
                    return (promptId, string.Empty, SeedNotFound, string.Empty, false);
                }
                string filename =
                    imageInfo.Value<string>("filename") ?? string.Empty;
                string subfolder =
                    imageInfo.Value<string>("subfolder") ?? string.Empty;
                long seed = SeedNotFound;
                JObject promptGraph = GetPromptGraph(historyEntry);
                if (promptGraph != null)
                {
                    if (!TryFindSeedUpstream(promptGraph, outputNodeId, new HashSet<string>(), out seed))
                    {
                        TryFindAnySeed(promptGraph, out seed);
                    }
                }
                bool success = !string.IsNullOrWhiteSpace(filename) && IsExecutionSuccessful(historyEntry);
                return (promptId, filename, seed, subfolder, success);
            }
            catch
            {
                return (string.Empty, string.Empty, SeedNotFound, string.Empty, false);
            }
        }
        private static JObject GetHistoryEntry(JObject historyOut, out string promptId)
        {
            promptId = string.Empty;

            // Already-unwrapped history entry.
            if (historyOut["outputs"] is JObject)
            {
                promptId = GetPromptIdFromEntry(historyOut);
                return historyOut;
            }

            // Standard response:
            //
            // {
            //     "prompt-id": {
            //         "prompt": [...],
            //         "outputs": {...}
            //     }
            // }
            foreach (JProperty property in historyOut.Properties())
            {
                JObject candidate = property.Value as JObject;

                if (!(candidate?["outputs"] is JObject))
                    continue;
                promptId = property.Name;
                if (string.IsNullOrWhiteSpace(promptId))
                    promptId = GetPromptIdFromEntry(candidate);
                return candidate;
            }
            return null;
        }
        private static string GetPromptIdFromEntry(
            JObject historyEntry)
        {
            if (historyEntry == null)
                return string.Empty;

            // Support a custom response containing a direct prompt_id field.
            string directPromptId =
                historyEntry.Value<string>("prompt_id");

            if (!string.IsNullOrWhiteSpace(directPromptId))
                return directPromptId;

            // Standard ComfyUI history:
            //
            // prompt[0] = queue number
            // prompt[1] = prompt ID
            // prompt[2] = API workflow graph
            JArray promptArray = historyEntry["prompt"] as JArray;
            if (promptArray == null || promptArray.Count <= 1)
                return string.Empty;
            JToken promptIdToken = promptArray[1];
            if (promptIdToken == null ||
                promptIdToken.Type == JTokenType.Null ||
                promptIdToken is JObject ||
                promptIdToken is JArray)
            {
                return string.Empty;
            }
            return promptIdToken.ToString();
        }
        private static bool TryGetFirstOutputImage(
            JObject historyEntry,
            out JObject imageInfo,
            out string outputNodeId)
        {
            imageInfo = null;
            outputNodeId = null;

            JObject outputs = historyEntry["outputs"] as JObject;

            if (outputs == null)
                return false;

            JObject firstImage = null;
            string firstImageNodeId = null;

            foreach (JProperty nodeProperty in outputs.Properties())
            {
                JObject nodeOutput = nodeProperty.Value as JObject;
                JArray images = nodeOutput?["images"] as JArray;
                if (images == null) continue;
                foreach (JToken imageToken in images)
                {
                    JObject image = imageToken as JObject;
                    if (image == null) continue;
                    string filename = image.Value<string>("filename");
                    if (string.IsNullOrWhiteSpace(filename)) continue;
                    if (firstImage == null)
                    {
                        firstImage = image;
                        firstImageNodeId = nodeProperty.Name;
                    }
                    // Prefer a final output image over a temp/preview image.
                    string type = image.Value<string>("type");
                    if (string.Equals(type, "output", StringComparison.OrdinalIgnoreCase))
                    {
                        imageInfo = image;
                        outputNodeId = nodeProperty.Name;
                        return true;
                    }
                }
            }
            if (firstImage != null)
            {
                imageInfo = firstImage;
                outputNodeId = firstImageNodeId;
                return true;
            }
            return false;
        }
        private static JObject GetPromptGraph(JObject historyEntry)
        {
            JToken promptToken = historyEntry["prompt"];
            JArray promptArray = promptToken as JArray;
            if (promptArray != null)
            {
                // Standard ComfyUI history:
                // [queueNumber, promptId, workflowGraph, ...]
                if (promptArray.Count > 2 &&
                    promptArray[2] is JObject)
                {
                    return (JObject)promptArray[2];
                }

                // Fallback for possible older or custom response formats.
                if (promptArray.Count > 1 &&
                    promptArray[1] is JObject)
                {
                    return (JObject)promptArray[1];
                }

                return null;
            }
            // Support a directly supplied workflow graph.
            JObject promptObject = promptToken as JObject;

            if (promptObject == null) return null;
            JObject nestedPrompt = promptObject["prompt"] as JObject;
            return nestedPrompt ?? promptObject;
        }
        private static bool TryFindSeedUpstream(JObject promptGraph, string nodeId, HashSet<string> visited, out long seed)
        {
            seed = -1;
            if (promptGraph == null || string.IsNullOrWhiteSpace(nodeId) || !visited.Add(nodeId))
            {
                return false;
            }
            JObject node = promptGraph[nodeId] as JObject;
            JObject inputs = node?["inputs"] as JObject;
            if (inputs == null) return false;
            // Standard KSampler uses "seed".
            // RandomNoise and some custom samplers use "noise_seed".
            string[] seedNames = { "seed", "noise_seed", "random_seed" };
            foreach (string seedName in seedNames)
            {
                JToken seedToken = inputs[seedName];
                if (TryReadLong(seedToken, out seed)) return true;
            }
            // Follow connections upstream:
            // "images": ["8", 0]
            foreach (JProperty input in inputs.Properties())
            {
                JArray connection = input.Value as JArray;
                if (!IsNodeConnection(connection)) continue;
                string upstreamNodeId = connection[0].ToString();
                if (TryFindSeedUpstream(promptGraph, upstreamNodeId, visited, out seed))
                {
                    return true;
                }
            }
            return false;
        }
        private static bool TryFindAnySeed(JObject promptGraph, out long seed)
        {
            seed = -1;
            foreach (JProperty nodeProperty in promptGraph.Properties())
            {
                JObject inputs = nodeProperty.Value["inputs"] as JObject;
                if (inputs == null) continue;

                if (TryReadLong(inputs["seed"], out seed) ||
                    TryReadLong(inputs["noise_seed"], out seed) ||
                    TryReadLong(inputs["random_seed"], out seed))
                {
                    return true;
                }
            }
            return false;
        }
        private static bool IsNodeConnection(JArray value)
        {
            if (value == null || value.Count != 2) return false;

            bool validNodeId =
                value[0].Type == JTokenType.String ||
                value[0].Type == JTokenType.Integer;

            bool validOutputIndex =
                value[1].Type == JTokenType.Integer;

            return validNodeId && validOutputIndex;
        }
        private static bool TryReadLong(JToken token, out long value)
        {
            value = -1;
            if (token == null ||
                token.Type == JTokenType.Null ||
                token is JArray ||
                token is JObject)
            {
                return false;
            }
            return long.TryParse(
                token.ToString(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out value);
        }
        private static bool IsExecutionSuccessful(JObject historyEntry)
        {
            JObject status = historyEntry["status"] as JObject;

            // An image in outputs is sufficient when status is absent.
            if (status == null) return true;

            bool? completed = status.Value<bool?>("completed");
            string statusText = status.Value<string>("status_str");

            if (completed.HasValue && !completed.Value) return false;

            if (string.Equals(statusText, "error", StringComparison.OrdinalIgnoreCase) || string.Equals(statusText, "failed", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            string messages = status["messages"]?.ToString();
            if (!string.IsNullOrEmpty(messages) && messages.IndexOf("execution_error", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return false;
            }
            return true;
        }
    }
    //@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@   

    public class ComfyImageGeneration
    {
        public string PromptId { get; set; }
        public bool Success { get; set; }

        // output
        public string Filename { get; set; }
        public string Subfolder { get; set; }
        public string OutputType { get; set; }

        // sampling
        public long? Seed { get; set; }
        public int? Steps { get; set; }
        public double? Cfg { get; set; }
        public string Sampler { get; set; }
        public string Scheduler { get; set; }
        public double? Denoise { get; set; }

        // image
        public int? Width { get; set; }
        public int? Height { get; set; }
        public int? BatchSize { get; set; }

        // text
        public string Positive { get; set; }
        public string Negative { get; set; }

        // models
        public string Checkpoint { get; set; }
        public string Unet { get; set; }
        public string Vae { get; set; }
        public string Clip { get; set; }

        public List<ComfyLoraInfo> Loras { get; set; } =
            new List<ComfyLoraInfo>();
    }

    public class ComfyLoraInfo
    {
        public string Name { get; set; }
        public double? Strength { get; set; }

        public override string ToString()
        {
            return Strength.HasValue
                ? Name + " (" + Strength.Value.ToString("0.###") + ")"
                : Name;
        }
    }

    public static class ComfyHistoryParser
    {
        public static List<ComfyImageGeneration> Parse(string json)
        {
            var result = new List<ComfyImageGeneration>();

            JObject root = JObject.Parse(json);

            // Normally /history returns:
            //
            // {
            //    "prompt-id": { ... }
            // }
            //
            // But allow a single history object too.
            if (root["prompt"] is JArray)
            {
                ParseHistoryItem(
                    null,
                    root,
                    result);
            }
            else
            {
                foreach (JProperty p in root.Properties())
                {
                    if (p.Value is JObject history)
                        ParseHistoryItem(
                            p.Name,
                            history,
                            result);
                }
            }

            return result;
        }

        // --------------------------------------------------------------------

        private static void ParseHistoryItem(
            string outerPromptId,
            JObject history,
            List<ComfyImageGeneration> result)
        {
            JArray promptArray = history["prompt"] as JArray;

            if (promptArray == null ||
                promptArray.Count < 3)
                return;

            JObject nodes = promptArray[2] as JObject;

            if (nodes == null)
                return;

            JObject outputs =
                history["outputs"] as JObject
                ?? new JObject();

            string promptId =
                outerPromptId ??
                promptArray[1]?.ToString();

            bool success =
                history["status"]?["completed"]?.Value<bool>() == true &&
                string.Equals(
                    history["status"]?["status_str"]?.ToString(),
                    "success",
                    StringComparison.OrdinalIgnoreCase);

            // Iterate output nodes that actually produced images.
            foreach (JProperty outputProperty in outputs.Properties())
            {
                JObject output = outputProperty.Value as JObject;

                JArray images = output?["images"] as JArray;

                if (images == null || images.Count == 0)
                    continue;

                string saveNodeId = outputProperty.Name;

                JObject saveNode = GetNode(nodes, saveNodeId);

                // Find the sampler upstream from this particular output.
                string samplerNodeId = FindUpstreamNode(
                    nodes,
                    saveNodeId,
                    "KSampler",
                    "KSamplerAdvanced");

                JObject samplerNode =
                    GetNode(nodes, samplerNodeId);

                JObject samplerInputs =
                    samplerNode?["inputs"] as JObject;

                // Common request data for all images produced by this
                // SaveImage node.
                ComfyImageGeneration common =
                    new ComfyImageGeneration();

                common.PromptId = promptId;
                common.Success = success;

                if (samplerInputs != null)
                {
                    common.Seed =
                        GetLong(samplerInputs["seed"]);

                    common.Steps =
                        GetInt(samplerInputs["steps"]);

                    common.Cfg =
                        GetDouble(samplerInputs["cfg"]);

                    common.Sampler =
                        GetString(samplerInputs["sampler_name"]);

                    common.Scheduler =
                        GetString(samplerInputs["scheduler"]);

                    common.Denoise =
                        GetDouble(samplerInputs["denoise"]);

                    common.Positive =
                        ResolveConditioningText(
                            samplerInputs["positive"],
                            nodes,
                            outputs);

                    common.Negative =
                        ResolveConditioningText(
                            samplerInputs["negative"],
                            nodes,
                            outputs);

                    ReadDimensions(
                        samplerInputs["latent_image"],
                        nodes,
                        outputs,
                        common);

                    ReadModels(
                        samplerInputs,
                        saveNode,
                        nodes,
                        common);
                }

                // One result object per generated file.
                foreach (JObject image in images.OfType<JObject>())
                {
                    ComfyImageGeneration g =
                        Clone(common);

                    g.Filename =
                        image["filename"]?.ToString();

                    g.Subfolder =
                        image["subfolder"]?.ToString();

                    g.OutputType =
                        image["type"]?.ToString();

                    result.Add(g);
                }
            }
        }

        // ====================================================================
        // PROMPTS
        // ====================================================================

        private static string ResolveConditioningText(
            JToken token,
            JObject nodes,
            JObject outputs)
        {
            string nodeId;
            int outputIndex;

            if (!TryGetReference(
                token,
                out nodeId,
                out outputIndex))
            {
                return GetString(token);
            }

            JObject node = GetNode(nodes, nodeId);

            if (node == null)
                return null;

            string type =
                node["class_type"]?.ToString();

            JObject inputs =
                node["inputs"] as JObject;

            if (type == "ConditioningZeroOut")
                return "";

            if (type == "CLIPTextEncode")
            {
                return ResolveString(
                    inputs?["text"],
                    nodes,
                    outputs,
                    new HashSet<string>());
            }

            // Search upstream for a text encoder.
            string encodeId =
                FindUpstreamNode(
                    nodes,
                    nodeId,
                    "CLIPTextEncode");

            if (encodeId != null)
            {
                JObject encode =
                    GetNode(nodes, encodeId);

                return ResolveString(
                    encode?["inputs"]?["text"],
                    nodes,
                    outputs,
                    new HashSet<string>());
            }

            return null;
        }

        // Resolve strings through PrimitiveString, switches,
        // concatenation, PreviewAny etc.
        private static string ResolveString(
            JToken token,
            JObject nodes,
            JObject outputs,
            HashSet<string> visited)
        {
            if (token == null)
                return null;

            if (token.Type == JTokenType.String)
                return token.Value<string>();

            if (token.Type == JTokenType.Integer ||
                token.Type == JTokenType.Float ||
                token.Type == JTokenType.Boolean)
                return token.ToString();

            string nodeId;
            int outputIndex;

            if (!TryGetReference(
                token,
                out nodeId,
                out outputIndex))
                return null;

            if (!visited.Add(nodeId))
                return null;

            // Runtime output has priority.
            //
            // Important for Krea's generated/refined prompt:
            //
            // outputs["30:20"]["text"][0]
            string runtimeText =
                GetRuntimeText(outputs, nodeId);

            if (runtimeText != null)
                return runtimeText;

            JObject node =
                GetNode(nodes, nodeId);

            if (node == null)
                return null;

            string type =
                node["class_type"]?.ToString();

            JObject inputs =
                node["inputs"] as JObject;

            if (inputs == null)
                return null;

            if (type == "PrimitiveStringMultiline" ||
                type == "PrimitiveString")
            {
                return ResolveString(
                    inputs["value"],
                    nodes,
                    outputs,
                    visited);
            }

            if (type == "StringConcatenate")
            {
                string a =
                    ResolveString(
                        inputs["string_a"],
                        nodes,
                        outputs,
                        new HashSet<string>(visited));

                string b =
                    ResolveString(
                        inputs["string_b"],
                        nodes,
                        outputs,
                        new HashSet<string>(visited));

                string delimiter =
                    ResolveString(
                        inputs["delimiter"],
                        nodes,
                        outputs,
                        new HashSet<string>(visited))
                    ?? "";

                return (a ?? "") +
                       delimiter +
                       (b ?? "");
            }

            if (type == "ComfySwitchNode")
            {
                bool? sw =
                    ResolveBoolean(
                        inputs["switch"],
                        nodes);

                if (sw == true)
                {
                    return ResolveString(
                        inputs["on_true"],
                        nodes,
                        outputs,
                        visited);
                }

                if (sw == false)
                {
                    return ResolveString(
                        inputs["on_false"],
                        nodes,
                        outputs,
                        visited);
                }
            }

            if (type == "PreviewAny")
            {
                return ResolveString(
                    inputs["source"],
                    nodes,
                    outputs,
                    visited);
            }

            if (type == "CLIPTextEncode")
            {
                return ResolveString(
                    inputs["text"],
                    nodes,
                    outputs,
                    visited);
            }

            // Generic fallbacks for other utility nodes.
            if (inputs["text"] != null)
            {
                string s = ResolveString(
                    inputs["text"],
                    nodes,
                    outputs,
                    visited);

                if (s != null)
                    return s;
            }

            if (inputs["value"] != null)
            {
                string s = ResolveString(
                    inputs["value"],
                    nodes,
                    outputs,
                    visited);

                if (s != null)
                    return s;
            }

            return null;
        }

        private static string GetRuntimeText(
            JObject outputs,
            string nodeId)
        {
            JToken t =
                outputs[nodeId]?["text"];

            if (t is JArray a && a.Count > 0)
                return a[0]?.ToString();

            if (t != null &&
                t.Type == JTokenType.String)
                return t.ToString();

            return null;
        }

        // ====================================================================
        // DIMENSIONS
        // ====================================================================

        private static void ReadDimensions(
            JToken latentReference,
            JObject nodes,
            JObject outputs,
            ComfyImageGeneration g)
        {
            string latentNodeId =
                FindUpstreamNodeFromReference(
                    nodes,
                    latentReference,
                    "EmptyLatentImage");

            JObject latent =
                GetNode(nodes, latentNodeId);

            if (latent == null)
                return;

            JObject inputs =
                latent["inputs"] as JObject;

            if (inputs == null)
                return;

            g.Width =
                ResolveInteger(
                    inputs["width"],
                    nodes);

            g.Height =
                ResolveInteger(
                    inputs["height"],
                    nodes);

            g.BatchSize =
                ResolveInteger(
                    inputs["batch_size"],
                    nodes);
        }

        private static int? ResolveInteger(
            JToken token,
            JObject nodes)
        {
            if (token == null)
                return null;

            if (token.Type == JTokenType.Integer)
                return token.Value<int>();

            string nodeId;
            int outputIndex;

            if (!TryGetReference(
                token,
                out nodeId,
                out outputIndex))
                return null;

            JObject node =
                GetNode(nodes, nodeId);

            if (node == null)
                return null;

            string type =
                node["class_type"]?.ToString();

            JObject inputs =
                node["inputs"] as JObject;

            // ComfyUI built-in ResolutionSelector.
            if (type == "ResolutionSelector")
            {
                int width;
                int height;

                if (CalculateResolutionSelector(
                    inputs,
                    out width,
                    out height))
                {
                    // output 0 = width
                    // output 1 = height
                    if (outputIndex == 0)
                        return width;

                    if (outputIndex == 1)
                        return height;
                }
            }

            if (inputs?["value"]?.Type ==
                JTokenType.Integer)
            {
                return inputs["value"].Value<int>();
            }

            return null;
        }

        private static bool CalculateResolutionSelector(
            JObject inputs,
            out int width,
            out int height)
        {
            width = 0;
            height = 0;

            string aspect =
                inputs?["aspect_ratio"]?.ToString();

            double? megapixels =
                GetDouble(inputs?["megapixels"]);

            int? multiple =
                GetInt(inputs?["multiple"]);

            if (aspect == null ||
                !megapixels.HasValue)
                return false;

            int colon =
                aspect.IndexOf(':');

            if (colon < 1)
                return false;

            string left =
                aspect.Substring(0, colon);

            string right =
                aspect.Substring(colon + 1)
                      .Split(' ')[0];

            int rw;
            int rh;

            if (!int.TryParse(left, out rw) ||
                !int.TryParse(right, out rh))
                return false;

            int m = multiple ?? 8;

            double totalPixels =
                megapixels.Value * 1024.0 * 1024.0;

            double scale =
                Math.Sqrt(
                    totalPixels /
                    ((double)rw * rh));

            width =
                (int)Math.Round(
                    rw * scale / m) * m;

            height =
                (int)Math.Round(
                    rh * scale / m) * m;

            return true;
        }

        // ====================================================================
        // MODELS
        // ====================================================================

        private static void ReadModels(
            JObject samplerInputs,
            JObject saveNode,
            JObject nodes,
            ComfyImageGeneration g)
        {
            JToken modelRef =
                samplerInputs["model"];

            string checkpointId =
                FindUpstreamNodeFromReference(
                    nodes,
                    modelRef,
                    "CheckpointLoaderSimple");

            if (checkpointId != null)
            {
                g.Checkpoint =
                    GetNode(nodes, checkpointId)?
                        ["inputs"]?["ckpt_name"]?
                        .ToString();
            }

            string unetId =
                FindUpstreamNodeFromReference(
                    nodes,
                    modelRef,
                    "UNETLoader");

            if (unetId != null)
            {
                g.Unet =
                    GetNode(nodes, unetId)?
                        ["inputs"]?["unet_name"]?
                        .ToString();
            }

            foreach (string loraId in
                     FindAllUpstreamNodes(
                         nodes,
                         modelRef,
                         "LoraLoaderModelOnly",
                         "LoraLoader"))
            {
                JObject lora =
                    GetNode(nodes, loraId);

                g.Loras.Add(
                    new ComfyLoraInfo
                    {
                        Name =
                            lora?["inputs"]?["lora_name"]?
                            .ToString(),

                        Strength =
                            GetDouble(
                                lora?["inputs"]?
                                    ["strength_model"])
                    });
            }

            // CLIP is reachable through positive conditioning.
            string clipId =
                FindUpstreamNodeFromReference(
                    nodes,
                    samplerInputs["positive"],
                    "CLIPLoader");

            if (clipId != null)
            {
                g.Clip =
                    GetNode(nodes, clipId)?
                        ["inputs"]?["clip_name"]?
                        .ToString();
            }

            // VAE is upstream of SaveImage -> VAEDecode.
            JToken imageRef =
                saveNode?["inputs"]?["images"];

            string vaeId =
                FindUpstreamNodeFromReference(
                    nodes,
                    imageRef,
                    "VAELoader");

            if (vaeId != null)
            {
                g.Vae =
                    GetNode(nodes, vaeId)?
                        ["inputs"]?["vae_name"]?
                        .ToString();
            }
            else if (checkpointId != null)
            {
                // VAE came from the checkpoint itself.
                g.Vae = "<checkpoint>";
            }
        }

        // ====================================================================
        // GRAPH SEARCH
        // ====================================================================

        private static string FindUpstreamNode(
            JObject nodes,
            string startNodeId,
            params string[] classTypes)
        {
            if (startNodeId == null)
                return null;

            return FindUpstreamRecursive(
                nodes,
                startNodeId,
                new HashSet<string>(),
                new HashSet<string>(classTypes));
        }

        private static string FindUpstreamNodeFromReference(
            JObject nodes,
            JToken reference,
            params string[] classTypes)
        {
            string nodeId;
            int outputIndex;

            if (!TryGetReference(
                reference,
                out nodeId,
                out outputIndex))
                return null;

            return FindUpstreamNode(
                nodes,
                nodeId,
                classTypes);
        }

        private static string FindUpstreamRecursive(
            JObject nodes,
            string nodeId,
            HashSet<string> visited,
            HashSet<string> wanted)
        {
            if (!visited.Add(nodeId))
                return null;

            JObject node =
                GetNode(nodes, nodeId);

            if (node == null)
                return null;

            string type =
                node["class_type"]?.ToString();

            if (wanted.Contains(type))
                return nodeId;

            JObject inputs =
                node["inputs"] as JObject;

            if (inputs == null)
                return null;

            foreach (JProperty p in inputs.Properties())
            {
                foreach (string refId in
                         EnumerateReferences(p.Value))
                {
                    string found =
                        FindUpstreamRecursive(
                            nodes,
                            refId,
                            visited,
                            wanted);

                    if (found != null)
                        return found;
                }
            }

            return null;
        }

        private static List<string> FindAllUpstreamNodes(
            JObject nodes,
            JToken reference,
            params string[] classTypes)
        {
            var result = new List<string>();

            string nodeId;
            int outputIndex;

            if (!TryGetReference(
                reference,
                out nodeId,
                out outputIndex))
                return result;

            FindAllRecursive(
                nodes,
                nodeId,
                new HashSet<string>(),
                new HashSet<string>(classTypes),
                result);

            return result;
        }

        private static void FindAllRecursive(
            JObject nodes,
            string nodeId,
            HashSet<string> visited,
            HashSet<string> wanted,
            List<string> result)
        {
            if (!visited.Add(nodeId))
                return;

            JObject node =
                GetNode(nodes, nodeId);

            if (node == null)
                return;

            string type =
                node["class_type"]?.ToString();

            if (wanted.Contains(type))
                result.Add(nodeId);

            JObject inputs =
                node["inputs"] as JObject;

            if (inputs == null)
                return;

            foreach (JProperty p in inputs.Properties())
            {
                foreach (string refId in
                         EnumerateReferences(p.Value))
                {
                    FindAllRecursive(
                        nodes,
                        refId,
                        visited,
                        wanted,
                        result);
                }
            }
        }

        private static IEnumerable<string>
            EnumerateReferences(JToken token)
        {
            string nodeId;
            int outputIndex;

            if (TryGetReference(
                token,
                out nodeId,
                out outputIndex))
            {
                yield return nodeId;
                yield break;
            }

            if (token is JContainer container)
            {
                foreach (JToken child in container.Children())
                {
                    foreach (string s in
                             EnumerateReferences(child))
                    {
                        yield return s;
                    }
                }
            }
        }

        private static bool TryGetReference(
            JToken token,
            out string nodeId,
            out int outputIndex)
        {
            nodeId = null;
            outputIndex = 0;

            JArray a = token as JArray;

            if (a == null || a.Count < 2)
                return false;

            if (a[0].Type != JTokenType.String ||
                a[1].Type != JTokenType.Integer)
                return false;

            nodeId =
                a[0].Value<string>();

            outputIndex =
                a[1].Value<int>();

            return true;
        }

        // ====================================================================
        // BOOLEAN
        // ====================================================================

        private static bool? ResolveBoolean(
            JToken token,
            JObject nodes)
        {
            if (token == null)
                return null;

            if (token.Type == JTokenType.Boolean)
                return token.Value<bool>();

            string nodeId;
            int outputIndex;

            if (!TryGetReference(
                token,
                out nodeId,
                out outputIndex))
                return null;

            JObject node =
                GetNode(nodes, nodeId);

            if (node == null)
                return null;

            JToken value =
                node["inputs"]?["value"];

            if (value?.Type ==
                JTokenType.Boolean)
                return value.Value<bool>();

            return null;
        }

        // ====================================================================
        // UTILITIES
        // ====================================================================

        private static JObject GetNode(
            JObject nodes,
            string id)
        {
            if (id == null)
                return null;

            return nodes[id] as JObject;
        }

        private static string GetString(
            JToken token)
        {
            if (token == null ||
                token.Type == JTokenType.Null)
                return null;

            return token.ToString();
        }

        private static long? GetLong(
            JToken token)
        {
            if (token == null)
                return null;

            long value;

            if (long.TryParse(
                token.ToString(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out value))
                return value;

            return null;
        }

        private static int? GetInt(
            JToken token)
        {
            if (token == null)
                return null;

            int value;

            if (int.TryParse(
                token.ToString(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out value))
                return value;

            return null;
        }

        private static double? GetDouble(
            JToken token)
        {
            if (token == null)
                return null;

            double value;

            if (double.TryParse(
                token.ToString(),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out value))
                return value;

            return null;
        }

        private static ComfyImageGeneration Clone(
            ComfyImageGeneration x)
        {
            return new ComfyImageGeneration
            {
                PromptId = x.PromptId,
                Success = x.Success,

                Seed = x.Seed,
                Steps = x.Steps,
                Cfg = x.Cfg,
                Sampler = x.Sampler,
                Scheduler = x.Scheduler,
                Denoise = x.Denoise,

                Width = x.Width,
                Height = x.Height,
                BatchSize = x.BatchSize,

                Positive = x.Positive,
                Negative = x.Negative,

                Checkpoint = x.Checkpoint,
                Unet = x.Unet,
                Vae = x.Vae,
                Clip = x.Clip,

                Loras = x.Loras
                    .Select(z => new ComfyLoraInfo
                    {
                        Name = z.Name,
                        Strength = z.Strength
                    })
                    .ToList()
            };
        }
    }

}


