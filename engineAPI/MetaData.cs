using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.Net.Http;
using Newtonsoft.Json;
using Path = System.IO.Path;
using UtilsNS;
using System.Text;
using scripthea.viewer;
using scripthea.options;
using Newtonsoft.Json.Linq;
using System.Globalization;
using System.IO.Compression;

namespace scripthea.engineAPI
{
    #region ComfyMetadataReader
    public static class ComfyMetadataReader
    {
        private static readonly byte[] PngSignature = { 137, 80, 78, 71, 13, 10, 26, 10 };

        private static readonly string[] ReducedSet =
        { "positive", "negative", "width", "height", "seed", "steps", "cfg", "sampler_name", "scheduler", "denoise", "model" };
        /// <summary>
        /// Reads a reduced set of commonly useful ComfyUI parameters.
        ///
        /// Possible output keys:
        /// positive, negative, width, height, seed, steps, cfg,
        /// sampler_name, scheduler, denoise, model.
        ///
        /// Only parameters found in the PNG are added to itemMap.
        /// </summary>
        public static bool GetReducedMetadataComfy( string imageFilePath,  out Dictionary<string, string> itemMap)
        {
            itemMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            Dictionary<string, string> fullMetadata;

            if (!GetMetadataComfy(imageFilePath, out fullMetadata))
                return false;

            string promptJson;

            if (fullMetadata.TryGetValue("prompt", out promptJson) &&
                !string.IsNullOrWhiteSpace(promptJson))
            {
                try
                {
                    JObject prompt = JObject.Parse(promptJson);
                    JObject sampler = FindPrimarySampler(prompt);

                    if (sampler != null)
                    {
                        JObject inputs = sampler["inputs"] as JObject;

                        if (inputs != null)
                        {
                            AddReducedValue(
                                itemMap,
                                "seed",
                                GetScalarInput(inputs, "seed", "noise_seed"));

                            AddReducedValue(
                                itemMap,
                                "steps",
                                GetScalarInput(inputs, "steps"));

                            AddReducedValue(
                                itemMap,
                                "cfg",
                                GetScalarInput(inputs, "cfg"));

                            AddReducedValue(
                                itemMap,
                                "sampler_name",
                                GetScalarInput(inputs, "sampler_name"));

                            AddReducedValue(
                                itemMap,
                                "scheduler",
                                GetScalarInput(inputs, "scheduler"));

                            AddReducedValue(
                                itemMap,
                                "denoise",
                                GetScalarInput(inputs, "denoise"));

                            string positive = FindUserPromptUpstream(
                                prompt,
                                inputs["positive"],
                                new HashSet<string>(
                                    StringComparer.OrdinalIgnoreCase),
                                0);
                            // Standard workflows normally have the prompt directly
                            // inside CLIPTextEncode.
                            if (string.IsNullOrWhiteSpace(positive))
                            {
                                positive = ResolvePromptText(
                                    prompt,
                                    inputs["positive"]);
                            }

                            AddReducedValue(
                                itemMap,
                                "positive",
                                positive);

                            // Krea-2 creates negative conditioning by zeroing the
                            // positive conditioning. It does not have a negative prompt.
                            if (!IsConditioningZeroOut(
                                prompt,
                                inputs["negative"]))
                            {
                                AddReducedValue(
                                    itemMap,
                                    "negative",
                                    ResolvePromptText(
                                        prompt,
                                        inputs["negative"]));
                            }
                            string width;
                            string height;

                            if (FindDimensionsUpstream(
                                prompt,
                                inputs["latent_image"],
                                new HashSet<string>(
                                    StringComparer.OrdinalIgnoreCase),
                                out width,
                                out height))
                            {
                                AddReducedValue(itemMap, "width", width);
                                AddReducedValue(itemMap, "height", height);
                            }

                            string model = FindModelUpstream(
                                prompt,
                                inputs["model"],
                                new HashSet<string>(
                                    StringComparer.OrdinalIgnoreCase));

                            AddReducedValue(itemMap, "model", model);
                        }
                    }
                    // Fallback for workflows where the dimensions or model are
                    // not directly upstream from the selected sampler.
                    AddDimensionsFromAnyNode(prompt, itemMap);
                    AddModelFromAnyNode(prompt, itemMap);
                }
                catch (JsonException)
                {
                    // Fall back to the flattened metadata below.
                }
            }

            // Krea-2 and newer workflows may store the user-facing values
            // inside nested workflow subgraphs.
            AddReducedValuesFromWorkflow(
                fullMetadata,
                itemMap);

            // If dimensions still cannot be resolved from the workflow,
            // use the actual PNG dimensions.
            AddPngDimensionsIfMissing(
                imageFilePath,
                itemMap);

            // Use flattened prompt metadata only as the final fallback.
            AddReducedFallbackValues(
                itemMap,
                fullMetadata);

            return itemMap.Count > 0;
        }
        private static string FindUserPromptUpstream( JObject prompt, JToken connection,  HashSet<string> visitedNodes, int depth)
        {
            if (prompt == null ||
                connection == null ||
                visitedNodes == null ||
                depth > 40)
            {
                return null;
            }
            JObject node;
            string nodeId;

            if (!TryGetConnectedNode(
                prompt,
                connection,
                out node,
                out nodeId))
            {
                return null;
            }

            if (!visitedNodes.Add(nodeId))
                return null;

            JObject inputs = node["inputs"] as JObject;

            if (inputs == null)
                return null;

            string title = GetNodeTitle(node);
            string classType =
                node.Value<string>("class_type") ??
                string.Empty;

            /*
             * Krea-2:
             *
             * class_type = PrimitiveStringMultiline
             * _meta.title = Text String (User Prompt)
             * inputs.value = actual user prompt
             */
            if (IsUserPromptTitle(title))
            {
                string value = GetScalarInput(
                    inputs,
                    "value",
                    "text",
                    "prompt");

                if (!string.IsNullOrWhiteSpace(value))
                    return value;
            }
            /*
             * Additional fallback for custom workflows which use a
             * text primitive without the standard Krea-2 title.
             */
            if (IsTextPrimitiveNode(classType) &&
                title.IndexOf(
                    "system",
                    StringComparison.OrdinalIgnoreCase) < 0 &&
                title.IndexOf(
                    "negative",
                    StringComparison.OrdinalIgnoreCase) < 0)
            {
                string primitiveValue = GetScalarInput(
                    inputs,
                    "value");

                if (!string.IsNullOrWhiteSpace(primitiveValue) &&
                    title.IndexOf(
                        "prompt",
                        StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return primitiveValue;
                }
            }
            /*
             * Follow only inputs which can reasonably carry text.
             * This avoids following model, CLIP, VAE and Boolean links.
             */
            foreach (JProperty property in inputs.Properties())
            {
                if (!IsTextPathInput(property.Name))
                    continue;

                string result = FindUserPromptUpstream(
                    prompt,
                    property.Value,
                    visitedNodes,
                    depth + 1);

                if (!string.IsNullOrWhiteSpace(result))
                    return result;
            }
            return null;
        }
        private static bool IsUserPromptTitle(
            string title)
        {
            if (string.IsNullOrWhiteSpace(title))
                return false;

            if (title.IndexOf(
                    "negative",
                    StringComparison.OrdinalIgnoreCase) >= 0 ||
                title.IndexOf(
                    "system",
                    StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return false;
            }

            return
                title.IndexOf(
                    "user prompt",
                    StringComparison.OrdinalIgnoreCase) >= 0 ||
                title.IndexOf(
                    "positive prompt",
                    StringComparison.OrdinalIgnoreCase) >= 0;
        }
        private static bool IsTextPrimitiveNode(
            string classType)
        {
            if (string.IsNullOrWhiteSpace(classType))
                return false;

            return
                classType.Equals(
                    "PrimitiveStringMultiline",
                    StringComparison.OrdinalIgnoreCase) ||
                classType.Equals(
                    "PrimitiveString",
                    StringComparison.OrdinalIgnoreCase) ||
                classType.Equals(
                    "String",
                    StringComparison.OrdinalIgnoreCase);
        }
        private static bool IsTextPathInput(
            string inputName)
        {
            if (string.IsNullOrWhiteSpace(inputName))
                return false;

            switch (inputName.ToLowerInvariant())
            {
                case "text":
                case "prompt":
                case "source":
                case "conditioning":
                case "string":
                case "string_a":
                case "string_b":
                case "on_true":
                case "on_false":
                case "positive":
                    return true;

                default:
                    return false;
            }
        }
        private static string GetNodeTitle(
            JObject node)
        {
            if (node == null)
                return string.Empty;

            return
                node.SelectToken("_meta.title")?.Value<string>() ??
                node.Value<string>("title") ??
                string.Empty;
        }
        private static bool IsConditioningZeroOut(
            JObject prompt,
            JToken connection)
        {
            JObject node;
            string nodeId;

            if (!TryGetConnectedNode(
                prompt,
                connection,
                out node,
                out nodeId))
            {
                return false;
            }
            string classType =
                node.Value<string>("class_type") ??
                string.Empty;

            return classType.Equals(
                "ConditioningZeroOut",
                StringComparison.OrdinalIgnoreCase);
        }

        private static void AddReducedValuesFromWorkflow( Dictionary<string, string> fullMetadata, Dictionary<string, string> reducedMap)
        {
            string workflowJson;

            if (!fullMetadata.TryGetValue(
                    "workflow",
                    out workflowJson) ||
                string.IsNullOrWhiteSpace(workflowJson))
            {
                return;
            }

            try
            {
                JToken workflow = JToken.Parse(workflowJson);

                List<JObject> nodes = new List<JObject>();

                CollectWorkflowNodes(
                    workflow,
                    nodes);

                if (!reducedMap.ContainsKey("positive"))
                {
                    string positive = FindWorkflowPrompt(
                        nodes,
                        false);

                    AddReducedValue(
                        reducedMap,
                        "positive",
                        positive);
                }

                if (!reducedMap.ContainsKey("negative"))
                {
                    string negative = FindWorkflowPrompt(
                        nodes,
                        true);

                    AddReducedValue(
                        reducedMap,
                        "negative",
                        negative);
                }

                if (!reducedMap.ContainsKey("width") ||
                    !reducedMap.ContainsKey("height"))
                {
                    string width;
                    string height;

                    if (TryFindWorkflowDimensions(
                        nodes,
                        out width,
                        out height))
                    {
                        AddReducedValue(
                            reducedMap,
                            "width",
                            width);

                        AddReducedValue(
                            reducedMap,
                            "height",
                            height);
                    }
                }
            }
            catch (JsonException)
            {
                // Invalid or absent workflow metadata.
            }
        }
        private static string FindWorkflowPrompt(List<JObject> nodes, bool negative)
        {
            if (nodes == null)
                return null;

            // First use explicitly titled prompt nodes.
            foreach (JObject node in nodes)
            {
                string title =
                    node.Value<string>("title") ??
                    string.Empty;

                bool titleIsPrompt =
                    title.IndexOf(
                        "prompt",
                        StringComparison.OrdinalIgnoreCase) >= 0;

                bool titleIsNegative =
                    title.IndexOf(
                        "negative",
                        StringComparison.OrdinalIgnoreCase) >= 0;

                bool titleIsUserPrompt =
                    title.IndexOf(
                        "user prompt",
                        StringComparison.OrdinalIgnoreCase) >= 0;

                bool titleIsPositivePrompt =
                    title.IndexOf(
                        "positive prompt",
                        StringComparison.OrdinalIgnoreCase) >= 0;

                bool titleIsSystemPrompt =
                    title.IndexOf(
                        "system prompt",
                        StringComparison.OrdinalIgnoreCase) >= 0;

                if (negative)
                {
                    if (titleIsPrompt && titleIsNegative)
                    {
                        string value =
                            GetFirstWorkflowWidgetString(node);

                        if (!string.IsNullOrWhiteSpace(value))
                            return value;
                    }
                }
                else
                {
                    if (!titleIsNegative &&
                        !titleIsSystemPrompt &&
                        (titleIsUserPrompt ||
                         titleIsPositivePrompt))
                    {
                        string value =
                            GetFirstWorkflowWidgetString(node);

                        if (!string.IsNullOrWhiteSpace(value))
                            return value;
                    }
                }
            }
            if (negative)
            {
                // Do not guess which CLIPTextEncode is negative when
                // no explicit negative title is available.
                return null;
            }
            // Fallback for workflows containing one ordinary
            // CLIPTextEncode node.
            foreach (JObject node in nodes)
            {
                string type =
                    node.Value<string>("type") ??
                    string.Empty;

                if (!type.Equals("CLIPTextEncode",  StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                string title =
                    node.Value<string>("title") ??
                    string.Empty;
                if (title.IndexOf("negative", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }
                string value =
                    GetFirstWorkflowWidgetString(node);

                if (!string.IsNullOrWhiteSpace(value))
                    return value;
            }
            return null;
        }
        private static string GetFirstWorkflowWidgetString( JObject node)
        {
            if (node == null)
                return null;

            JArray widgets =
                node["widgets_values"] as JArray;

            if (widgets == null)
                return null;

            foreach (JToken widget in widgets)
            {
                if (widget == null ||
                    widget.Type != JTokenType.String)
                {
                    continue;
                }

                string value = widget.Value<string>();

                if (!string.IsNullOrWhiteSpace(value))
                    return value;
            }

            return null;
        }
        private static bool TryFindWorkflowDimensions( List<JObject> nodes, out string width, out string height)
        {
            width = null;
            height = null;

            if (nodes == null)
                return false;

            foreach (JObject node in nodes)
            {
                string type =
                    node.Value<string>("type") ??
                    string.Empty;

                bool isLatentNode =
                    type.IndexOf(
                        "EmptyLatent",
                        StringComparison.OrdinalIgnoreCase) >= 0 ||
                    type.IndexOf(
                        "EmptySD3Latent",
                        StringComparison.OrdinalIgnoreCase) >= 0;

                if (!isLatentNode)
                    continue;

                width = GetWorkflowWidgetValue(
                    node,
                    "width");

                height = GetWorkflowWidgetValue(
                    node,
                    "height");

                // Some workflow nodes do not provide a complete input-to-widget
                // mapping. For EmptyLatentImage, the first two widget values are
                // normally width and height.
                if (string.IsNullOrWhiteSpace(width) ||
                    string.IsNullOrWhiteSpace(height))
                {
                    JArray widgets =
                        node["widgets_values"] as JArray;

                    if (widgets != null &&
                        widgets.Count >= 2)
                    {
                        width = WorkflowScalarToString(
                            widgets[0]);

                        height = WorkflowScalarToString(
                            widgets[1]);
                    }
                }

                int widthValue;
                int heightValue;

                if (int.TryParse(width, out widthValue) &&
                    int.TryParse(height, out heightValue) &&
                    widthValue > 0 &&
                    heightValue > 0)
                {
                    return true;
                }
                width = null;
                height = null;
            }

            return false;
        }
        /// <summary>
        /// Maps an input such as "width" to the corresponding entry
        /// in widgets_values.
        /// </summary>
        private static string GetWorkflowWidgetValue( JObject node, string inputName)
        {
            if (node == null ||
                string.IsNullOrWhiteSpace(inputName))
            {
                return null;
            }

            JArray inputs =
                node["inputs"] as JArray;

            JArray widgets =
                node["widgets_values"] as JArray;

            if (inputs == null || widgets == null)
                return null;

            int widgetIndex = 0;

            foreach (JToken inputToken in inputs)
            {
                JObject input =
                    inputToken as JObject;

                if (input == null)
                    continue;

                // Only inputs containing a widget consume an entry
                // in widgets_values.
                if (input["widget"] == null)
                    continue;

                string name =
                    input.Value<string>("name");

                if (string.Equals(
                        name,
                        inputName,
                        StringComparison.OrdinalIgnoreCase))
                {
                    if (widgetIndex >= widgets.Count)
                        return null;

                    return WorkflowScalarToString(
                        widgets[widgetIndex]);
                }

                widgetIndex++;
            }

            return null;
        }
        private static void AddPngDimensionsIfMissing(string imageFilePath, Dictionary<string, string> itemMap)
        {
            if (itemMap.ContainsKey("width") &&
                itemMap.ContainsKey("height"))
            {
                return;
            }

            int width;
            int height;

            if (!TryReadPngDimensions(
                imageFilePath,
                out width,
                out height))
            {
                return;
            }

            AddReducedValue(
                itemMap,
                "width",
                width.ToString());

            AddReducedValue(
                itemMap,
                "height",
                height.ToString());
        }

        private static bool TryReadPngDimensions(
            string imageFilePath,
            out int width,
            out int height)
        {
            width = 0;
            height = 0;

            if (string.IsNullOrWhiteSpace(imageFilePath) ||
                !File.Exists(imageFilePath))
            {
                return false;
            }

            try
            {
                using (FileStream stream = new FileStream(
                    imageFilePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite))
                {
                    if (!ReadAndValidatePngSignature(stream))
                        return false;

                    uint chunkLength =
                        ReadUInt32BigEndian(stream);

                    byte[] chunkTypeBytes =
                        ReadExactly(stream, 4);

                    string chunkType =
                        Encoding.ASCII.GetString(
                            chunkTypeBytes);

                    if (!chunkType.Equals(
                            "IHDR",
                            StringComparison.Ordinal) ||
                        chunkLength < 8)
                    {
                        return false;
                    }

                    byte[] data =
                        ReadExactly(
                            stream,
                            (int)chunkLength);

                    uint pngWidth =
                        ((uint)data[0] << 24) |
                        ((uint)data[1] << 16) |
                        ((uint)data[2] << 8) |
                        data[3];

                    uint pngHeight =
                        ((uint)data[4] << 24) |
                        ((uint)data[5] << 16) |
                        ((uint)data[6] << 8) |
                        data[7];

                    if (pngWidth == 0 ||
                        pngHeight == 0 ||
                        pngWidth > int.MaxValue ||
                        pngHeight > int.MaxValue)
                    {
                        return false;
                    }

                    width = (int)pngWidth;
                    height = (int)pngHeight;

                    return true;
                }
            }
            catch
            {
                width = 0;
                height = 0;

                return false;
            }
        }
        private static string WorkflowScalarToString(
            JToken token)
        {
            if (token == null ||
                token.Type == JTokenType.Null ||
                token.Type == JTokenType.Undefined ||
                token.Type == JTokenType.Array ||
                token.Type == JTokenType.Object)
            {
                return null;
            }

            if (token.Type == JTokenType.String)
                return token.Value<string>();

            return token.ToString(
                Formatting.None);
        }
        /// <summary>
        /// Recursively finds workflow nodes, including nodes contained
        /// inside definitions.subgraphs.
        /// </summary>
        private static void CollectWorkflowNodes(
            JToken token,
            List<JObject> nodes)
        {
            if (token == null)
                return;

            JObject obj = token as JObject;

            if (obj != null)
            {
                if (obj["type"] != null &&
                    obj["widgets_values"] is JArray)
                {
                    nodes.Add(obj);
                }

                foreach (JProperty property in obj.Properties())
                {
                    CollectWorkflowNodes(
                        property.Value,
                        nodes);
                }

                return;
            }

            JArray array = token as JArray;

            if (array != null)
            {
                foreach (JToken child in array)
                {
                    CollectWorkflowNodes(
                        child,
                        nodes);
                }
            }
        }
        private static JObject FindPrimarySampler(JObject prompt)
        {
            JObject selectedSampler = null;
            int selectedScore = int.MinValue;
            long selectedNodeId = long.MinValue;

            foreach (JProperty property in prompt.Properties())
            {
                JObject node = property.Value as JObject;

                if (node == null)
                    continue;

                string classType =
                    node.Value<string>("class_type") ?? string.Empty;

                bool isSampler =
                    classType.Equals(
                        "KSampler",
                        StringComparison.OrdinalIgnoreCase) ||
                    classType.Equals(
                        "KSamplerAdvanced",
                        StringComparison.OrdinalIgnoreCase);

                if (!isSampler)
                    continue;

                JObject inputs = node["inputs"] as JObject;
                int score = 0;

                if (classType.Equals(
                    "KSampler",
                    StringComparison.OrdinalIgnoreCase))
                {
                    score += 100;
                }
                else
                {
                    score += 90;
                }

                if (inputs != null)
                {
                    if (inputs["positive"] != null)
                        score += 10;

                    if (inputs["negative"] != null)
                        score += 10;

                    if (inputs["steps"] != null)
                        score += 5;

                    if (inputs["seed"] != null ||
                        inputs["noise_seed"] != null)
                    {
                        score += 5;
                    }
                }
                long nodeId;

                if (!long.TryParse(property.Name, out nodeId))
                    nodeId = 0;

                if (selectedSampler == null ||
                    score > selectedScore ||
                    (score == selectedScore && nodeId > selectedNodeId))
                {
                    selectedSampler = node;
                    selectedScore = score;
                    selectedNodeId = nodeId;
                }
            }
            return selectedSampler;
        }
        private static string GetScalarInput(
            JObject inputs,
            params string[] inputNames)
        {
            if (inputs == null || inputNames == null)
                return null;

            foreach (string inputName in inputNames)
            {
                JToken value = inputs[inputName];

                if (value == null ||
                    value.Type == JTokenType.Null ||
                    value.Type == JTokenType.Undefined ||
                    value.Type == JTokenType.Array ||
                    value.Type == JTokenType.Object)
                {
                    continue;
                }

                if (value.Type == JTokenType.String)
                    return value.Value<string>();

                return value.ToString(Formatting.None);
            }

            return null;
        }
        private static string ResolvePromptText(
            JObject prompt,
            JToken input)
        {
            List<string> textItems = new List<string>();

            CollectPromptText(
                prompt,
                input,
                new HashSet<string>(
                    StringComparer.OrdinalIgnoreCase),
                textItems,
                0);

            return string.Join(
                Environment.NewLine,
                textItems.ToArray());
        }
        private static void CollectPromptText(
            JObject prompt,
            JToken input,
            HashSet<string> visitedNodes,
            List<string> textItems,
            int depth)
        {
            if (input == null || depth > 30)
                return;

            if (input.Type == JTokenType.String)
            {
                AddDistinctText(
                    textItems,
                    input.Value<string>());

                return;
            }

            JObject node;
            string nodeId;

            if (!TryGetConnectedNode(
                prompt,
                input,
                out node,
                out nodeId))
            {
                return;
            }

            if (!visitedNodes.Add(nodeId))
                return;

            JObject inputs = node["inputs"] as JObject;

            if (inputs == null)
                return;

            bool localTextFound = false;

            string[] textInputNames =
            {
        "text",
        "text_g",
        "text_l"
    };

            foreach (string textInputName in textInputNames)
            {
                string text = GetScalarInput(
                    inputs,
                    textInputName);

                if (!string.IsNullOrWhiteSpace(text))
                {
                    AddDistinctText(textItems, text);
                    localTextFound = true;
                }
            }

            // CLIP text nodes normally contain their text locally.
            // There is no need to follow their clip/model connection.
            if (localTextFound)
                return;

            // Handles conditioning combine, concat, zero-out,
            // set-area and similar intermediate nodes.
            foreach (JProperty property in inputs.Properties())
            {
                JObject connectedNode;
                string connectedNodeId;

                if (TryGetConnectedNode(
                    prompt,
                    property.Value,
                    out connectedNode,
                    out connectedNodeId))
                {
                    CollectPromptText(
                        prompt,
                        property.Value,
                        visitedNodes,
                        textItems,
                        depth + 1);
                }
            }
        }

        private static void AddDistinctText(
            List<string> items,
            string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return;

            foreach (string existing in items)
            {
                if (string.Equals(
                    existing,
                    value,
                    StringComparison.Ordinal))
                {
                    return;
                }
            }

            items.Add(value);
        }

        private static bool FindDimensionsUpstream(
            JObject prompt,
            JToken connection,
            HashSet<string> visitedNodes,
            out string width,
            out string height)
        {
            width = null;
            height = null;

            JObject node;
            string nodeId;

            if (!TryGetConnectedNode(
                prompt,
                connection,
                out node,
                out nodeId))
            {
                return false;
            }

            if (!visitedNodes.Add(nodeId))
                return false;

            JObject inputs = node["inputs"] as JObject;

            if (inputs == null)
                return false;

            width = GetScalarInput(inputs, "width");
            height = GetScalarInput(inputs, "height");

            if (!string.IsNullOrWhiteSpace(width) &&
                !string.IsNullOrWhiteSpace(height))
            {
                return true;
            }

            foreach (JProperty property in inputs.Properties())
            {
                JObject connectedNode;
                string connectedNodeId;

                if (!TryGetConnectedNode(
                    prompt,
                    property.Value,
                    out connectedNode,
                    out connectedNodeId))
                {
                    continue;
                }

                if (FindDimensionsUpstream(
                    prompt,
                    property.Value,
                    visitedNodes,
                    out width,
                    out height))
                {
                    return true;
                }
            }

            width = null;
            height = null;

            return false;
        }

        private static string FindModelUpstream(
            JObject prompt,
            JToken connection,
            HashSet<string> visitedNodes)
        {
            if (connection == null)
                return null;

            if (connection.Type == JTokenType.String)
                return connection.Value<string>();

            JObject node;
            string nodeId;

            if (!TryGetConnectedNode(
                prompt,
                connection,
                out node,
                out nodeId))
            {
                return null;
            }

            if (!visitedNodes.Add(nodeId))
                return null;

            JObject inputs = node["inputs"] as JObject;

            if (inputs == null)
                return null;

            string model = GetScalarInput(
                inputs,
                "ckpt_name",
                "unet_name",
                "model_name",
                "model");

            if (!string.IsNullOrWhiteSpace(model))
                return model;

            // Prefer following an input specifically named "model".
            if (inputs["model"] != null)
            {
                model = FindModelUpstream(
                    prompt,
                    inputs["model"],
                    visitedNodes);

                if (!string.IsNullOrWhiteSpace(model))
                    return model;
            }

            // Handles model patchers, LoRA loaders and similar nodes.
            foreach (JProperty property in inputs.Properties())
            {
                JObject connectedNode;
                string connectedNodeId;

                if (!TryGetConnectedNode(
                    prompt,
                    property.Value,
                    out connectedNode,
                    out connectedNodeId))
                {
                    continue;
                }

                model = FindModelUpstream(
                    prompt,
                    property.Value,
                    visitedNodes);

                if (!string.IsNullOrWhiteSpace(model))
                    return model;
            }

            return null;
        }

        private static bool TryGetConnectedNode(
            JObject prompt,
            JToken token,
            out JObject node,
            out string nodeId)
        {
            node = null;
            nodeId = null;

            JArray link = token as JArray;

            if (link == null || link.Count < 2)
                return false;

            if (link[0] == null)
                return false;

            nodeId = link[0].ToString();

            if (string.IsNullOrWhiteSpace(nodeId))
                return false;

            node = prompt[nodeId] as JObject;

            return node != null;
        }

        private static void AddDimensionsFromAnyNode(
            JObject prompt,
            Dictionary<string, string> itemMap)
        {
            if (itemMap.ContainsKey("width") &&
                itemMap.ContainsKey("height"))
            {
                return;
            }

            foreach (JProperty property in prompt.Properties())
            {
                JObject node = property.Value as JObject;

                if (node == null)
                    continue;

                JObject inputs = node["inputs"] as JObject;

                if (inputs == null)
                    continue;

                string width = GetScalarInput(inputs, "width");
                string height = GetScalarInput(inputs, "height");

                if (string.IsNullOrWhiteSpace(width) ||
                    string.IsNullOrWhiteSpace(height))
                {
                    continue;
                }

                AddReducedValue(itemMap, "width", width);
                AddReducedValue(itemMap, "height", height);

                return;
            }
        }
        private static void AddModelFromAnyNode(
            JObject prompt,
            Dictionary<string, string> itemMap)
        {
            if (itemMap.ContainsKey("model"))
                return;

            foreach (JProperty property in prompt.Properties())
            {
                JObject node = property.Value as JObject;

                if (node == null)
                    continue;

                JObject inputs = node["inputs"] as JObject;

                if (inputs == null)
                    continue;

                string model = GetScalarInput(
                    inputs,
                    "ckpt_name",
                    "unet_name",
                    "model_name");

                if (!string.IsNullOrWhiteSpace(model))
                {
                    AddReducedValue(itemMap, "model", model);
                    return;
                }
            }
        }
        private static void AddReducedFallbackValues(
            Dictionary<string, string> reducedMap,
            Dictionary<string, string> fullMap)
        {
            AddReducedFallback(
                reducedMap,
                fullMap,
                "seed",
                ".seed",
                ".noise_seed");

            AddReducedFallback(
                reducedMap,
                fullMap,
                "steps",
                ".steps");

            AddReducedFallback(
                reducedMap,
                fullMap,
                "cfg",
                ".cfg");

            AddReducedFallback(
                reducedMap,
                fullMap,
                "sampler_name",
                ".sampler_name");

            AddReducedFallback(
                reducedMap,
                fullMap,
                "scheduler",
                ".scheduler");

            AddReducedFallback(
                reducedMap,
                fullMap,
                "denoise",
                ".denoise");

            AddReducedFallback(
                reducedMap,
                fullMap,
                "width",
                ".width");

            AddReducedFallback(
                reducedMap,
                fullMap,
                "height",
                ".height");

            AddReducedFallback(
                reducedMap,
                fullMap,
                "model",
                ".ckpt_name",
                ".unet_name",
                ".model_name");
        }

        private static void AddReducedFallback(
            Dictionary<string, string> reducedMap,
            Dictionary<string, string> fullMap,
            string reducedKey,
            params string[] suffixes)
        {
            if (reducedMap.ContainsKey(reducedKey))
                return;

            string value = FindPreferredFlattenedValue(
                fullMap,
                suffixes);

            AddReducedValue(
                reducedMap,
                reducedKey,
                value);
        }

        private static string FindPreferredFlattenedValue(
            Dictionary<string, string> fullMap,
            params string[] suffixes)
        {
            if (fullMap == null || suffixes == null)
                return null;

            // Prefer convenient KSampler entries.
            foreach (string suffix in suffixes)
            {
                foreach (KeyValuePair<string, string> item in fullMap)
                {
                    if (!IsUsableReducedScalar(item.Value))
                        continue;

                    if (item.Key.IndexOf(
                            "KSampler[",
                            StringComparison.OrdinalIgnoreCase) >= 0 &&
                        item.Key.EndsWith(
                            suffix,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        return item.Value;
                    }
                }
            }

            // Otherwise accept the first plain scalar value.
            foreach (string suffix in suffixes)
            {
                foreach (KeyValuePair<string, string> item in fullMap)
                {
                    if (!IsUsableReducedScalar(item.Value))
                        continue;

                    if (item.Key.EndsWith(
                        suffix,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        return item.Value;
                    }
                }
            }

            return null;
        }

        private static bool IsUsableReducedScalar(
            string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return false;

            string trimmed = value.TrimStart();

            // ComfyUI connections are represented as JSON arrays:
            // ["node_id", output_index]
            if (trimmed.StartsWith(
                    "[",
                    StringComparison.Ordinal) ||
                trimmed.StartsWith(
                    "{",
                    StringComparison.Ordinal))
            {
                return false;
            }

            return true;
        }
        private static void AddReducedValue(
            Dictionary<string, string> itemMap,
            string key,
            string value)
        {
            if (string.IsNullOrWhiteSpace(key) ||
                string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            bool allowed = false;

            foreach (string reducedKey in ReducedSet)
            {
                if (string.Equals(
                    reducedKey,
                    key,
                    StringComparison.OrdinalIgnoreCase))
                {
                    allowed = true;
                    break;
                }
            }

            if (!allowed)
                return;

            if (!itemMap.ContainsKey(key))
                itemMap.Add(key, value);
        }
        /// <summary>
        /// Reads textual metadata from a ComfyUI PNG file.
        ///
        /// Typical dictionary entries:
        ///     prompt
        ///     workflow
        ///     prompt.3.class_type
        ///     prompt.3.inputs.seed
        ///     KSampler[3].seed
        ///     CLIPTextEncode[6].text
        ///
        /// Returns true when at least one PNG metadata field is found.
        /// </summary>
        public static bool GetMetadataComfy(string imageFilePath, out Dictionary<string, string> itemMap)
        {
            itemMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            if (string.IsNullOrWhiteSpace(imageFilePath) || !File.Exists(imageFilePath))
            {
                return false;
            }
            try
            {
                using (FileStream stream = new FileStream(
                    imageFilePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite))
                {
                    if (!ReadAndValidatePngSignature(stream)) return false;

                    while (stream.Position < stream.Length)
                    {
                        uint chunkLength = ReadUInt32BigEndian(stream);

                        byte[] typeBytes = ReadExactly(stream, 4);
                        string chunkType = Encoding.ASCII.GetString(typeBytes);

                        if (chunkLength > int.MaxValue) return false;

                        bool isTextChunk = chunkType == "tEXt" || chunkType == "zTXt" || chunkType == "iTXt";

                        if (isTextChunk)
                        {
                            byte[] chunkData = ReadExactly(stream, (int)chunkLength);

                            string keyword; string value;

                            bool parsed = TryParseTextChunk(chunkType, chunkData, out keyword, out value);

                            if (parsed && !string.IsNullOrWhiteSpace(keyword))
                            {
                                AddValue(itemMap, keyword, value);
                                AddJsonMetadata(itemMap, keyword, value);

                                if (keyword.Equals("prompt", StringComparison.OrdinalIgnoreCase))
                                {
                                    AddComfyPromptParameters(itemMap, value);
                                }
                            }
                        }
                        else
                        {
                            SkipExactly(stream, chunkLength);
                        }
                        // Skip the PNG chunk CRC.
                        SkipExactly(stream, 4);
                        if (chunkType == "IEND") break;
                    }
                }
                return itemMap.Count > 0;
            }
            catch
            {
                itemMap.Clear();
                return false;
            }
        }
        private static bool ReadAndValidatePngSignature(Stream stream)
        {
            byte[] signature = ReadExactly(stream, PngSignature.Length);

            for (int i = 0; i < PngSignature.Length; i++)
            {
                if (signature[i] != PngSignature[i]) return false;
            }
            return true;
        }
        private static bool TryParseTextChunk(
            string chunkType,
            byte[] data,
            out string keyword,
            out string value)
        {
            keyword = null;
            value = null;
            try
            {
                if (chunkType == "tEXt")
                    return TryParseText(data, out keyword, out value);

                if (chunkType == "zTXt")
                    return TryParseCompressedText(data, out keyword, out value);

                if (chunkType == "iTXt")
                    return TryParseInternationalText(data, out keyword, out value);

                return false;
            }
            catch
            {
                keyword = null;
                value = null;
                return false;
            }
        }
        private static bool TryParseText(
            byte[] data,
            out string keyword,
            out string value)
        {
            keyword = null;
            value = null;

            int separator = FindZero(data, 0);

            if (separator < 0)
                return false;

            Encoding latin1 = Encoding.GetEncoding(28591);

            keyword = latin1.GetString(data, 0, separator);
            value = latin1.GetString(
                data,
                separator + 1,
                data.Length - separator - 1);

            return true;
        }
        private static bool TryParseCompressedText(
            byte[] data,
            out string keyword,
            out string value)
        {
            keyword = null;
            value = null;

            int separator = FindZero(data, 0);

            if (separator < 0 || separator + 2 > data.Length)
                return false;

            Encoding latin1 = Encoding.GetEncoding(28591);

            keyword = latin1.GetString(data, 0, separator);

            int compressionMethod = data[separator + 1];

            if (compressionMethod != 0)
                return false;

            int compressedOffset = separator + 2;
            int compressedCount = data.Length - compressedOffset;

            byte[] decompressed = DecompressZlib(
                data,
                compressedOffset,
                compressedCount);

            value = latin1.GetString(decompressed);

            return true;
        }
        private static bool TryParseInternationalText(
            byte[] data,
            out string keyword,
            out string value)
        {
            keyword = null;
            value = null;

            Encoding latin1 = Encoding.GetEncoding(28591);

            int position = 0;

            int keywordEnd = FindZero(data, position);

            if (keywordEnd < 0)
                return false;

            keyword = latin1.GetString(
                data,
                position,
                keywordEnd - position);

            position = keywordEnd + 1;

            if (position + 2 > data.Length)
                return false;

            int compressionFlag = data[position++];
            int compressionMethod = data[position++];

            // Language tag.
            int languageEnd = FindZero(data, position);

            if (languageEnd < 0)
                return false;

            position = languageEnd + 1;

            // Translated keyword.
            int translatedKeywordEnd = FindZero(data, position);

            if (translatedKeywordEnd < 0)
                return false;

            position = translatedKeywordEnd + 1;

            int textLength = data.Length - position;

            byte[] textBytes;

            if (compressionFlag == 1)
            {
                if (compressionMethod != 0)
                    return false;

                textBytes = DecompressZlib(
                    data,
                    position,
                    textLength);
            }
            else
            {
                textBytes = new byte[textLength];

                if (textLength > 0)
                {
                    Buffer.BlockCopy(
                        data,
                        position,
                        textBytes,
                        0,
                        textLength);
                }
            }
            value = Encoding.UTF8.GetString(textBytes);
            return true;
        }

        /// <summary>
        /// PNG compressed text uses a zlib wrapper:
        /// two header bytes, raw DEFLATE data, then a four-byte checksum.
        /// </summary>
        private static byte[] DecompressZlib(
            byte[] source,
            int offset,
            int count)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));

            if (offset < 0 ||
                count < 0 ||
                offset + count > source.Length)
            {
                throw new ArgumentOutOfRangeException();
            }

            // A zlib stream requires at least:
            // 2 header bytes + 4 checksum bytes.
            if (count < 6)
                throw new InvalidDataException("Invalid zlib data.");

            int deflateOffset = offset + 2;
            int deflateLength = count - 6;

            using (MemoryStream input = new MemoryStream(
                source,
                deflateOffset,
                deflateLength,
                false))
            using (DeflateStream inflater = new DeflateStream(
                input,
                CompressionMode.Decompress))
            using (MemoryStream output = new MemoryStream())
            {
                inflater.CopyTo(output);
                return output.ToArray();
            }
        }

        /// <summary>
        /// Adds all JSON leaf values using complete paths.
        ///
        /// Examples:
        ///     prompt.3.class_type
        ///     prompt.3.inputs.seed
        ///     workflow.nodes[0].type
        /// </summary>
        private static void AddJsonMetadata( Dictionary<string, string> itemMap, string rootName, string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return;

            try
            {
                JToken root = JToken.Parse(json);
                FlattenJson(itemMap, rootName, root);
            }
            catch (JsonException)
            {
                // The PNG field is ordinary text rather than JSON.
            }
        }
        private static void FlattenJson(
            Dictionary<string, string> itemMap,
            string path,
            JToken token)
        {
            if (token == null)
                return;

            JObject obj = token as JObject;

            if (obj != null)
            {
                foreach (JProperty property in obj.Properties())
                {
                    string childPath = string.IsNullOrEmpty(path)
                        ? property.Name
                        : path + "." + property.Name;

                    FlattenJson(itemMap, childPath, property.Value);
                }

                return;
            }

            JArray array = token as JArray;

            if (array != null)
            {
                for (int i = 0; i < array.Count; i++)
                {
                    string childPath = path + "[" + i + "]";
                    FlattenJson(itemMap, childPath, array[i]);
                }

                return;
            }

            string value;

            if (token.Type == JTokenType.Null ||
                token.Type == JTokenType.Undefined)
            {
                value = string.Empty;
            }
            else if (token.Type == JTokenType.String)
            {
                value = token.Value<string>();
            }
            else
            {
                value = token.ToString(Formatting.None);
            }

            AddValue(itemMap, path, value);
        }

        /// <summary>
        /// Creates convenient parameter names from the ComfyUI API prompt.
        ///
        /// Examples:
        ///     KSampler[3].seed
        ///     KSampler[3].steps
        ///     CheckpointLoaderSimple[4].ckpt_name
        ///     CLIPTextEncode[6].text
        /// </summary>
        private static void AddComfyPromptParameters( Dictionary<string, string> itemMap, string promptJson)
        {
            if (string.IsNullOrWhiteSpace(promptJson))
                return;

            try
            {
                JObject prompt = JObject.Parse(promptJson);

                foreach (JProperty nodeProperty in prompt.Properties())
                {
                    JObject node = nodeProperty.Value as JObject;

                    if (node == null)
                        continue;

                    string classType =
                        node.Value<string>("class_type") ?? "Node";

                    JObject inputs = node["inputs"] as JObject;

                    if (inputs == null)
                        continue;

                    foreach (JProperty input in inputs.Properties())
                    {
                        string key =
                            classType +
                            "[" +
                            nodeProperty.Name +
                            "]." +
                            input.Name;

                        string value;

                        if (input.Value.Type == JTokenType.String)
                        {
                            value = input.Value.Value<string>();
                        }
                        else
                        {
                            value = input.Value.ToString(Formatting.None);
                        }

                        AddValue(itemMap, key, value);
                    }
                }
            }
            catch (JsonException)
            {
                // Invalid or nonstandard prompt JSON.
            }
        }
        private static void AddValue(
            Dictionary<string, string> itemMap,
            string key,
            string value)
        {
            if (string.IsNullOrWhiteSpace(key))
                return;

            value = value ?? string.Empty;

            string existingValue;

            if (!itemMap.TryGetValue(key, out existingValue))
            {
                itemMap.Add(key, value);
                return;
            }

            if (string.Equals(existingValue, value, StringComparison.Ordinal))
                return;

            int index = 2;
            string uniqueKey;

            do
            {
                uniqueKey = key + "#" + index;
                index++;
            }
            while (itemMap.ContainsKey(uniqueKey));

            itemMap.Add(uniqueKey, value);
        }
        private static int FindZero(byte[] data, int startIndex)
        {
            if (data == null)
                return -1;

            for (int i = startIndex; i < data.Length; i++)
            {
                if (data[i] == 0)
                    return i;
            }

            return -1;
        }

        private static uint ReadUInt32BigEndian(Stream stream)
        {
            byte[] bytes = ReadExactly(stream, 4);

            return
                ((uint)bytes[0] << 24) |
                ((uint)bytes[1] << 16) |
                ((uint)bytes[2] << 8) |
                bytes[3];
        }

        private static byte[] ReadExactly(Stream stream, int count)
        {
            byte[] buffer = new byte[count];
            int offset = 0;

            while (offset < count)
            {
                int read = stream.Read(
                    buffer,
                    offset,
                    count - offset);

                if (read <= 0)
                    throw new EndOfStreamException();

                offset += read;
            }
            return buffer;
        }
        private static void SkipExactly(Stream stream, uint count)
        {
            if (count == 0)
                return;

            if (stream.CanSeek)
            {
                long newPosition = stream.Position + count;

                if (newPosition > stream.Length)
                    throw new EndOfStreamException();

                stream.Position = newPosition;
                return;
            }
            byte[] buffer = new byte[8192];
            uint remaining = count;
            while (remaining > 0)
            {
                int requested = (int)Math.Min((uint)buffer.Length, remaining);
                int read = stream.Read(buffer, 0, requested);
                if (read <= 0)
                    throw new EndOfStreamException();

                remaining -= (uint)read;
            }
        }
    }
    #endregion ComfyMetadataReader
}
