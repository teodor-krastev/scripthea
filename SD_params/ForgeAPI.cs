using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;

namespace scripthea.SD_params
{
    
    // ================================================================
    // Information returned by /sdapi/v1/sd-models
    // ================================================================

    public class SdModelInfo
    {
        [JsonProperty("title")]
        public string Title { get; set; }

        [JsonProperty("model_name")]
        public string ModelName { get; set; }

        [JsonProperty("hash")]
        public string Hash { get; set; }

        [JsonProperty("sha256")]
        public string Sha256 { get; set; }

        [JsonProperty("filename")]
        public string Filename { get; set; }

        [JsonProperty("config")]
        public string Config { get; set; }

        public override string ToString()
        {
            return Title ?? ModelName ?? Filename ?? "";
        }
    }

    // ================================================================
    // Sampler
    // ================================================================

    public class SdSamplerInfo
    {
        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("aliases")]
        public List<string> Aliases { get; set; }

        [JsonProperty("options")]
        public JObject Options { get; set; }

        public override string ToString()
        {
            return Name ?? "";
        }
    }

    // ================================================================
    // Scheduler
    // ================================================================

    public class SdSchedulerInfo
    {
        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("label")]
        public string Label { get; set; }

        [JsonProperty("aliases")]
        public List<string> Aliases { get; set; }

        public override string ToString()
        {
            return Label ?? Name ?? "";
        }
    }

    // ================================================================
    // VAE
    // ================================================================
    public class SdVaeInfo
    {
        [JsonProperty("model_name")]
        public string ModelName { get; set; }

        [JsonProperty("filename")]
        public string Filename { get; set; }

        public override string ToString()
        {
            return ModelName ?? Filename ?? "";
        }
    }
    // ================================================================
    // Upscaler
    // ================================================================
    public class SdUpscalerInfo
    {
        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("model_name")]
        public string ModelName { get; set; }

        [JsonProperty("model_path")]
        public string ModelPath { get; set; }

        [JsonProperty("scale")]
        public double? Scale { get; set; }

        public override string ToString()
        {
            return Name ?? "";
        }
    }
    // ================================================================
    // Complete snapshot of the API
    // ================================================================

    public class ForgeApiStatus
    {
        public bool IsOnline { get; internal set; }
        public HashSet<string> CommandFlagNames { get; internal set; }

        public string BaseUrl { get; internal set; }

        // Raw API objects. Very useful because Forge adds its own options.
        public JObject Options { get; internal set; }

        public JObject CommandFlags { get; internal set; }

        public JObject Memory { get; internal set; }

        public JObject Progress { get; internal set; }

        public JToken Scripts { get; internal set; }

        public JToken Extensions { get; internal set; }

        public List<SdModelInfo> Models { get; internal set; }

        public List<SdSamplerInfo> Samplers { get; internal set; }

        public List<string> Schedulers { get; internal set; }

        public List<SdVaeInfo> Vaes { get; internal set; }

        public List<SdUpscalerInfo> Upscalers { get; internal set; }

        // Obtained from /openapi.json
        public HashSet<string> Endpoints { get; internal set; }

        public HashSet<string> Txt2ImgFields { get; internal set; }

        public string CurrentModel
        {
            get
            {
                return Options?["sd_model_checkpoint"]?.ToString();
            }
        }
        public string CurrentVae
        {
            get
            {
                return Options?["sd_vae"]?.ToString();
            }
        }
        public int? ClipSkip
        {
            get
            {
                JToken token = Options?["CLIP_stop_at_last_layers"];
                if (token == null)  return null;
                int value;
                if (int.TryParse(token.ToString(), out value))
                    return value;

                return null;
            }
        }
        public bool SupportsEndpoint(string endpoint)
        {
            if (Endpoints == null)
                return false;

            return Endpoints.Contains(endpoint);
        }
        public bool SupportsTxt2ImgField(string name)
        {
            // If OpenAPI wasn't available, don't reject normal A1111 fields.
            if (Txt2ImgFields == null || Txt2ImgFields.Count == 0)
                return true;

            return Txt2ImgFields.Contains(name);
        }
    }

    // ================================================================
    // Common txt2img settings
    // ================================================================

    public class SdTxt2ImgSettings
    {
        public string Prompt { get; set; } = "";

        public string NegativePrompt { get; set; } = "";

        public int Steps { get; set; } = 20;

        public double CfgScale { get; set; } = 7.0;

        public int Width { get; set; } = 512;

        public int Height { get; set; } = 512;

        public long Seed { get; set; } = -1;

        public string Sampler { get; set; } = "Euler";

        // Optional because old A1111 versions did not expose it separately.
        public string Scheduler { get; set; }

        public int BatchSize { get; set; } = 1;

        public int Iterations { get; set; } = 1;

        public bool RestoreFaces { get; set; } = false;

        public bool Tiling { get; set; } = false;

        public bool SendImages { get; set; } = true;

        public bool SaveImages { get; set; } = false;

        // Useful for Forge/Neo models such as Flux-derived models.
        public double? DistilledCfgScale { get; set; }

        // Single-request A1111 options where supported.
        public JObject OverrideSettings { get; set; }

        // For anything new added by A1111/Forge/Neo.
        public JObject AdditionalParameters { get; set; }
    }

    // ================================================================
    // txt2img result
    // ================================================================

    public class SdGenerationResult
    {
        [JsonProperty("images")]
        public List<string> Images { get; set; }

        [JsonProperty("parameters")]
        public JObject Parameters { get; set; }

        [JsonProperty("info")]
        public string Info { get; set; }
    }

    // ================================================================
    // Main common API client
    // ================================================================

    public sealed class ForgeAPIclient : IDisposable
    {
        private readonly HttpClient http;
        public string BaseUrl { get; }

        public ForgeApiStatus Status { get; private set; }

        public ForgeAPIclient(ref HttpClient _http)
        {
            if (_http is null) throw new ArgumentNullException(nameof(_http));
            http = _http;
            http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        }
        public ForgeAPIclient( string baseUrl, string username = null, string password = null)
        {
            if (string.IsNullOrWhiteSpace(baseUrl))
                throw new ArgumentNullException(nameof(baseUrl));

            BaseUrl = baseUrl.TrimEnd('/');

            http = new HttpClient
            {
                BaseAddress = new Uri(BaseUrl + "/"),
                Timeout = TimeSpan.FromSeconds(30)
            };

            http.DefaultRequestHeaders.Accept.Add(
                new MediaTypeWithQualityHeaderValue("application/json"));

            if (!string.IsNullOrEmpty(username))
            {
                string auth =
                    Convert.ToBase64String(
                        Encoding.UTF8.GetBytes(
                            username + ":" + (password ?? "")));

                http.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Basic", auth);
            }
        }

        // ============================================================
        // 1. READ COMPLETE SERVER STATUS
        // ============================================================

        public async Task<ForgeApiStatus> ReadStatusAsync()
        {
            ForgeApiStatus status = new ForgeApiStatus
            {
                BaseUrl = BaseUrl,

                Models = new List<SdModelInfo>(),
                Samplers = new List<SdSamplerInfo>(),
                Schedulers = new List<string>(),
                Vaes = new List<SdVaeInfo>(),
                Upscalers = new List<SdUpscalerInfo>(),

                Endpoints = new HashSet<string>( StringComparer.OrdinalIgnoreCase),

                Txt2ImgFields = new HashSet<string>( StringComparer.OrdinalIgnoreCase),

                CommandFlagNames = new HashSet<string>( StringComparer.OrdinalIgnoreCase)
            };

            // This is our primary "are you an A1111 API?" test.
            status.Options =
                await GetJObjectAsync("sdapi/v1/options");

            status.IsOnline = true;

            // Optional but normally present.
            status.CommandFlags =
                await TryGetJObjectAsync("sdapi/v1/cmd-flags");

            // OpenAPI lets us discover capabilities dynamically.
            JObject openApi =
                await TryGetJObjectAsync("openapi.json");

            if (openApi != null)
            {
                ReadOpenApiCapabilities(
                    openApi,
                    status.Endpoints,
                    status.Txt2ImgFields,
                    status.CommandFlagNames);
            }
            //DetectBackend(status);

            status.Models =
                await TryGetListAsync<SdModelInfo>(
                    "sdapi/v1/sd-models");

            status.Samplers =
                await TryGetListAsync<SdSamplerInfo>(
                    "sdapi/v1/samplers");

            List<SdSchedulerInfo> Schedulers =
                await TryGetListAsync<SdSchedulerInfo>(
                    "sdapi/v1/schedulers");
            if (Schedulers.Count > 0)
            {
                foreach (SdSchedulerInfo si in Schedulers)
                    status.Schedulers.Add(si.Name);
            }
            else status.Schedulers = await GetSchedulersAsync(BaseUrl);

            status.Vaes =
                await TryGetListAsync<SdVaeInfo>(
                    "sdapi/v1/sd-vae");

            status.Upscalers =
                await TryGetListAsync<SdUpscalerInfo>(
                    "sdapi/v1/upscalers");

            status.Memory =
                await TryGetJObjectAsync(
                    "sdapi/v1/memory");

            // Avoid serialising a potentially large preview image.
            status.Progress =
                await TryGetJObjectAsync(
                    "sdapi/v1/progress?skip_current_image=true");

            status.Scripts =
                await TryGetAsync(
                    "sdapi/v1/scripts");

            status.Extensions =
                await TryGetAsync(
                    "sdapi/v1/extensions");

            Status = status;

            return status;
        }

        // ============================================================
        // BACKEND DETECTION
        // ============================================================

        
        // ============================================================
        // 2. SET GLOBAL OPTIONS
        // ============================================================

        public async Task SetOptionsAsync(JObject options)
        {
            if (options == null)
                throw new ArgumentNullException(nameof(options));

            await PostAsync(
                "sdapi/v1/options",
                options);
        }

        // ============================================================
        // Change current checkpoint
        // ============================================================

        public async Task SetModelAsync(string model)
        {
            if (string.IsNullOrWhiteSpace(model))
                throw new ArgumentNullException(nameof(model));

            JObject options = new JObject
            {
                ["sd_model_checkpoint"] = model
            };

            await SetOptionsAsync(options);
        }

        // ============================================================
        // 3. CREATE COMMON TXT2IMG JSON
        // ============================================================

        public JObject CreateTxt2ImgJson(
            SdTxt2ImgSettings settings)
        {
            if (settings == null)
                throw new ArgumentNullException(nameof(settings));

            JObject json = new JObject();

            AddTxt2Img(
                json, "prompt", settings.Prompt);

            AddTxt2Img(
                json, "negative_prompt", settings.NegativePrompt);

            AddTxt2Img(
                json, "steps", settings.Steps);

            AddTxt2Img(
                json, "cfg_scale", settings.CfgScale);

            AddTxt2Img(
                json, "width", settings.Width);

            AddTxt2Img(
                json, "height", settings.Height);

            AddTxt2Img(
                json, "seed", settings.Seed);

            AddTxt2Img(
                json, "batch_size", settings.BatchSize);

            AddTxt2Img(
                json, "n_iter", settings.Iterations);

            AddTxt2Img(
                json, "restore_faces", settings.RestoreFaces);

            AddTxt2Img(
                json, "tiling", settings.Tiling);

            AddTxt2Img(
                json, "send_images", settings.SendImages);

            AddTxt2Img(
                json, "save_images", settings.SaveImages);

            // sampler_name is preferable on newer implementations.
            if (SupportsTxt2ImgField("sampler_name"))
            {
                json["sampler_name"] =
                    settings.Sampler;
            }
            else
            {
                // Older API compatibility.
                json["sampler_index"] =
                    settings.Sampler;
            }

            // Only send scheduler if API explicitly advertises it.
            if (!string.IsNullOrWhiteSpace(settings.Scheduler)
                && SupportsTxt2ImgField("scheduler"))
            {
                json["scheduler"] =
                    settings.Scheduler;
            }

            // Forge / Forge Neo models can expose this.
            if (settings.DistilledCfgScale.HasValue
                && SupportsTxt2ImgField("distilled_cfg_scale"))
            {
                json["distilled_cfg_scale"] =
                    settings.DistilledCfgScale.Value;
            }

            if (settings.OverrideSettings != null
                && SupportsTxt2ImgField("override_settings"))
            {
                json["override_settings"] =
                    settings.OverrideSettings.DeepClone();
            }

            // Add future/new backend parameters,
            // but only if advertised by OpenAPI.
            if (settings.AdditionalParameters != null)
            {
                foreach (JProperty property
                    in settings.AdditionalParameters.Properties())
                {
                    if (SupportsTxt2ImgField(property.Name))
                    {
                        json[property.Name] =
                            property.Value.DeepClone();
                    }
                }
            }
            return json;
        }

        private void AddTxt2Img(
            JObject json,
            string name,
            object value)
        {
            if (!SupportsTxt2ImgField(name))
                return;

            json[name] =
                value == null
                    ? JValue.CreateNull()
                    : JToken.FromObject(value);
        }

        private bool SupportsTxt2ImgField(string name)
        {
            if (Status == null)
                return true;

            return Status.SupportsTxt2ImgField(name);
        }

        // ============================================================
        // GENERATE
        // ============================================================

        public async Task<SdGenerationResult> GenerateAsync(
            SdTxt2ImgSettings settings)
        {
            JObject request =
                CreateTxt2ImgJson(settings);

            JToken response =
                await PostAsync(
                    "sdapi/v1/txt2img",
                    request);

            return response.ToObject<SdGenerationResult>();
        }

        // ============================================================
        // INTERRUPT
        // ============================================================

        public async Task InterruptAsync()
        {
            await PostAsync(
                "sdapi/v1/interrupt",
                new JObject());
        }

        // ============================================================
        // HTTP helpers
        // ============================================================

        private async Task<JObject> GetJObjectAsync(
            string relativeUrl)
        {
            JToken token =
                await GetAsync(relativeUrl);

            JObject obj = token as JObject;

            if (obj == null)
                throw new InvalidOperationException(
                    "Expected JSON object from " + relativeUrl);

            return obj;
        }

        private async Task<JObject> TryGetJObjectAsync(
            string relativeUrl)
        {
            JToken token =
                await TryGetAsync(relativeUrl);

            return token as JObject;
        }

        private async Task<List<T>> TryGetListAsync<T>(
            string relativeUrl)
        {
            JToken token =
                await TryGetAsync(relativeUrl);

            if (!(token is JArray array))
                return new List<T>();

            return array.ToObject<List<T>>()
                ?? new List<T>();
        }

        private async Task<JToken> GetAsync(
            string relativeUrl)
        {
            using (HttpResponseMessage response =
                await http.GetAsync(relativeUrl))
            {
                string text =
                    await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException(
                        $"GET {relativeUrl} failed: " +
                        $"{(int)response.StatusCode} " +
                        response.ReasonPhrase +
                        "\n" + text);
                }

                if (string.IsNullOrWhiteSpace(text))
                    return new JObject();

                return JToken.Parse(text);
            }
        }

        private async Task<JToken> TryGetAsync(
            string relativeUrl)
        {
            try
            {
                return await GetAsync(relativeUrl);
            }
            catch
            {
                // Optional API endpoint.
                return null;
            }
        }

        private async Task<JToken> PostAsync(
            string relativeUrl,
            JToken json)
        {
            string text =
                json.ToString(Formatting.None);

            using (StringContent content =
                new StringContent(
                    text,
                    Encoding.UTF8,
                    "application/json"))
            using (HttpResponseMessage response =
                await http.PostAsync(
                    relativeUrl,
                    content))
            {
                string responseText =
                    await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException(
                        $"POST {relativeUrl} failed: " +
                        $"{(int)response.StatusCode} " +
                        response.ReasonPhrase +
                        "\n" + responseText);
                }

                if (string.IsNullOrWhiteSpace(responseText))
                    return new JObject();

                return JToken.Parse(responseText);
            }
        }

        // ============================================================
        // OPENAPI processing
        // ============================================================

        private static void ReadOpenApiCapabilities(
             JObject openApi,
             HashSet<string> endpoints,
             HashSet<string> txt2imgFields,
             HashSet<string> commandFlagNames)
        {
            // ------------------------------------------------------------
            // API endpoints
            // ------------------------------------------------------------

            JObject paths =
                openApi["paths"] as JObject;

            if (paths != null)
            {
                foreach (JProperty path in paths.Properties())
                    endpoints.Add(path.Name);
            }

            // ------------------------------------------------------------
            // txt2img fields
            // ------------------------------------------------------------

            JToken txt2imgSchema =
                openApi.SelectToken(
                    "paths['/sdapi/v1/txt2img']" +
                    ".post.requestBody.content" +
                    "['application/json'].schema");

            if (txt2imgSchema != null)
            {
                CollectSchemaProperties(
                    openApi,
                    txt2imgSchema,
                    txt2imgFields);
            }

            // ------------------------------------------------------------
            // Command-line flags
            //
            // FastAPI generates:
            //
            // components
            //   schemas
            //     Flags
            //       properties
            // ------------------------------------------------------------

            JObject flagProperties =
                openApi.SelectToken(
                    "components.schemas.Flags.properties")
                as JObject;

            if (flagProperties != null)
            {
                foreach (JProperty property
                    in flagProperties.Properties())
                {
                    commandFlagNames.Add(property.Name);
                }
            }
        }

        private static void CollectSchemaProperties(
            JObject root,
            JToken schema,
            HashSet<string> fields)
        {
            if (schema == null)
                return;

            JToken refToken = schema["$ref"];

            if (refToken != null)
            {
                JToken resolved =
                    ResolveJsonReference(
                        root,
                        refToken.ToString());

                if (resolved != null)
                {
                    CollectSchemaProperties(
                        root,
                        resolved,
                        fields);
                }

                return;
            }

            JObject properties =
                schema["properties"] as JObject;

            if (properties != null)
            {
                foreach (JProperty property
                    in properties.Properties())
                {
                    fields.Add(property.Name);
                }
            }

            JArray allOf =
                schema["allOf"] as JArray;

            if (allOf != null)
            {
                foreach (JToken item in allOf)
                {
                    CollectSchemaProperties(
                        root,
                        item,
                        fields);
                }
            }
        }

        private static JToken ResolveJsonReference(
            JObject root,
            string reference)
        {
            if (string.IsNullOrWhiteSpace(reference))
                return null;

            if (!reference.StartsWith("#/"))
                return null;

            string[] parts =
                reference.Substring(2)
                         .Split('/');

            JToken current = root;

            foreach (string rawPart in parts)
            {
                string part =
                    rawPart
                        .Replace("~1", "/")
                        .Replace("~0", "~");

                current = current?[part];

                if (current == null)
                    return null;
            }

            return current;
        }
        public void Dispose()
        {
            http.Dispose();
        }    
        //SSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSS    
        public static async Task<List<string>> GetSchedulersAsync(string baseUrl)
        {
            using (var http = new HttpClient())
            {
                baseUrl = baseUrl.TrimEnd('/');

                // 1. Standard A1111 / newer Forge endpoint
                try
                {
                    string json = await http.GetStringAsync(
                        baseUrl + "/sdapi/v1/schedulers");

                    JArray arr = JArray.Parse(json);

                    var result = arr
                        .Select(x => (string)x["label"] ?? (string)x["name"])
                        .Where(x => !string.IsNullOrWhiteSpace(x))
                        .ToList();

                    if (result.Count > 0)
                        return result;
                }
                catch
                {
                    // Try Gradio config below.
                }

                // 2. Forge/Gradio UI configuration
                try
                {
                    string json = await http.GetStringAsync(baseUrl + "/config");
                    JObject root = JObject.Parse(json);

                    JArray components = root["components"] as JArray;

                    if (components != null)
                    {
                        foreach (JObject component in components.OfType<JObject>())
                        {
                            JObject props = component["props"] as JObject;
                            if (props == null)
                                continue;

                            string elemId = (string)props["elem_id"];
                            string label = (string)props["label"];

                            if (elemId != "txt2img_scheduler" &&
                                !string.Equals(label, "Schedule type",
                                    StringComparison.OrdinalIgnoreCase))
                                continue;

                            JArray choices = props["choices"] as JArray;
                            if (choices == null)
                                continue;

                            var result = new List<string>();

                            foreach (JToken choice in choices)
                            {
                                if (choice.Type == JTokenType.String)
                                {
                                    result.Add((string)choice);
                                }
                                else if (choice is JArray pair && pair.Count > 0)
                                {
                                    // Gradio versions commonly store:
                                    // ["Karras", "Karras"]
                                    string s = (string)pair[0];
                                    if (!string.IsNullOrWhiteSpace(s))
                                        result.Add(s);
                                }
                            }

                            if (result.Count > 0)
                                return result;
                        }
                    }
                }
                catch
                {
                }

                // 3. Conservative fallback
                return new List<string>
                {
                    "Automatic",
                    "Uniform",
                    "Karras",
                    "Exponential",
                    "Polyexponential",
                    "SGM Uniform",
                    "KL Optimal",
                    "Align Your Steps",
                    "Simple",
                    "Normal",
                    "DDIM",
                    "Beta"
                };
            }
        }
    }
}
/* private static void DetectBackend(ForgeApiStatus status)
        {
            HashSet<string> flags = status.CommandFlagNames;
            HashSet<string> endpoints = status.Endpoints;

            // ============================================================
            // 1. FORGE NEO
            //
            // Check Neo FIRST because Neo also contains the Forge backend.
            // ============================================================

            if (HasAny(
                flags,
                "forge_ref_comfy_home",
                "forge_ref_comfy_yaml",
                "uv",
                "uv_symlink",
                "uv_local_cache",
                "adv_samplers",
                "ckpt_dirs",
                "lora_dirs",
                "vae_dirs",
                "text_encoder_dirs"))
            {
                status.Backend = SdBackendKind.ForgeNeo;

                status.DetectionReason =
                    "Forge Neo-specific command-line options detected.";

                return;
            }

            // ============================================================
            // 2. FORGE
            //
            // These are Forge backend options not normally present in A1111.
            //
            // Require several matches rather than one, to avoid accidentally
            // identifying an A1111 extension as Forge.
            // ============================================================

            string[] forgeMarkers =
            {
        "always_gpu",
        "always_high_vram",
        "always_normal_vram",
        "always_no_vram",
        "always_cpu",
        "always_offload_from_vram",

        "attention_pytorch",
        "attention_quad",

        "all_in_fp16",
        "all_in_fp32",

        "unet_in_fp16",
        "unet_in_bf16",
        "unet_in_fp8_e4m3fn",
        "unet_in_fp8_e5m2",

        "clip_in_fp8_e4m3fn",
        "clip_in_fp8_e5m2",

        "vae_in_cpu",
        "vae_in_bf16",

        "async_cuda_allocation"
    };

            int forgeScore =
                CountMatches(flags, forgeMarkers);

            // Your Forge installation currently scores well over 10.
            // Three is deliberately conservative.
            if (forgeScore >= 3)
            {
                status.Backend = SdBackendKind.Forge;

                status.DetectionReason =
                    $"Forge backend signature detected " +
                    $"({forgeScore} Forge-specific flags).";

                return;
            }

            // ============================================================
            // 3. A1111
            // ============================================================

            if (endpoints != null &&
                endpoints.Contains("/sdapi/v1/txt2img") &&
                endpoints.Contains("/sdapi/v1/options"))
            {
                status.Backend = SdBackendKind.A1111;

                status.DetectionReason =
                    "A1111-compatible API detected without Forge signatures.";

                return;
            }

            // ============================================================
            // UNKNOWN
            // ============================================================

            status.Backend = SdBackendKind.Unknown;

            status.DetectionReason =
                "SD-compatible API found, but backend could not be identified.";
        }
        private static int CountMatches(HashSet<string> set,  params string[] names)
        {
            if (set == null)
                return 0;

            int count = 0;

            foreach (string name in names)
            {
                if (set.Contains(name))
                    count++;
            }

            return count;
        }
        private static bool HasAny(HashSet<string> set, params string[] names)
        {
            if (set == null)
                return false;

            foreach (string name in names)
            {
                if (set.Contains(name))
                    return true;
            }

            return false;
        }
*/