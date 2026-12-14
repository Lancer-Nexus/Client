# Client patch groups

The active series contains 777 Client entries, five Protocol patches and two
native patches. Client patches 2500–2660 are consolidated into eight source
bundles, followed by a small overlay reconciliation patch and focused chat follow-ups. Each file belongs to one functional bundle; the combined output
preserves the integration, upstream compatibility fixes, tests and project
documentation.

The active source bundles cover these ranges:

| Bundle | Included Client patch range | Responsibility |
|---|---|---|
| 2500 | 2500–2546 | Sun lens effects, PBR, shadows, editor and GPU evidence |
| 2547 | 2547–2554 | Shadow capture follow-ups and renderer audit notes |
| 2555 | 2555–2568 | Atmosphere, dust, soft particles and retail visual comparisons |
| 2569 | 2569–2615 | Renderer parity, lighting, collision probes and projectile fades |
| 2616 | 2616–2633 | Guild, alliance, chat and party client runtime |
| 2634 | 2634–2644 | Planetary ring rendering and chat runtime corrections |
| 2645 | 2645–2654 | Transfer reconnect and social-manager corrections |
| 2655 | 2655–2660 | Guild/alliance UI, event presence, social icons and test-project Protocol reference |
| 2661 | — | Preserve the final social-manager resource overlay |
| 2662 | — | Sync event participant contract documentation into the Client Protocol copy |
| 2663 | 2663 | Highlight exact character mentions in Gateway chat with a configurable, persisted color |
| 2664 | 2664 | Propagate parallel worker exceptions and log server world-update failure context |
| 2890 | — | Reconcile SDL3 data-access and audio migration status with the current implementation and remaining acceptance work |
| 2891 | — | Use SDL3 filesystem metadata and directory creation for client data folders |
| 2892 | — | Reconcile stale SDL3 migration statements in the renderer roadmap |
| 2893 | — | Record a fresh SDL_GPU offscreen renderer-context smoke |
| 2894 | — | Record SDL3 OpenGL/Vulkan X11 render-context comparison and ICD resize findings |
| 2895 | — | Report logical, pixel and drawable sizes when SDL3 renderer smoke resize times out |
| 2896 | — | Use SDL3 path metadata for client data file-existence checks |
| 2897 | — | Update the ambient-light test for the HDR-aware SetLights signature |
| 2898 | — | Smoke SDL3 device rebinding with active loop and music streams |
| 2899 | — | Measure SDL3 and OpenAL Soft spatial panning with a controlled loopback probe |
| 2900 | — | Use SDL3 enumeration for shallow loose-VFS directory listings |
| 2901 | — | Add SDL3 and .NET directory enumeration runtime smokes |
| 2902 | — | Finish SDL3 data access and preserve OpenAL HRTF in automatic audio backend selection |

Five `protocol`-target entries mirror guild/alliance, chat, party and documentation
contracts and event participant documentation into the Client's pinned Protocol submodule. The patch history table
below retains original patch IDs for traceability; those IDs are not all separate
active series entries.

`base-client-commit`, `base-lancerdecode-commit` and `base-blurgtext-commit`
pin the source trees used for reconstruction. Update a pin only while porting
the full corresponding overlay. Protocol contract ownership remains in the
Protocol repository; `protocol`-target patches mirror those additions into the
Client's pinned Protocol submodule.

| Bundle | Responsibility |
|---|---|
| 2000 | Gateway sessions, characters, persistence and transfers |
| 2001 | NPC population, identity, checkpoints and handoffs |
| 2002 | Server lifecycle, operations, permissions and FLHookCompat |
| 2003 | Rendering, interface, materials, animation and THN |
| 2004 | Managed builds, shader toolchain, project and CI integration |
| 2005 | Dynamic market trades and trader routing |
| 2006 | Gameplay, SDL3 clipboard MIME ownership and upstream compatibility fixes |
| 2007 | NAP assets, packaging tools and editor workspace |
| 2008 | Audio decoder integration and room playlists |
| 2009 | Client and asset regression tests with synthetic fixtures |
| 2010 | Project findings, TODOs and graphics implementation plan |
| 2013 | Surface normal-map UV selection across metadata, tangent generation and shaders |
| 2014 | LancerEdit solar archetype material preview |
| 2015 | Sphere surface normalmaps |
| 2016 | Independent startup and configuration toggles for existing render features |
| 2017 | DFM normal-map UV0/UV1 comparison screenshots and report |
| 2018 | Rolling CPU frame-work and frame-pacing percentiles in the Debug overlay |
| 2019 | LancerEdit Surface profile selection and material binding inspector |
| 2020 | LancerEdit Surface-map editing, renderer guidance and comparison gallery |
| 2034 | Runtime supplemental roughness and metallic maps with independent controls |
| 2035 | Release PBR map leases and preserve room/backface lighting |
| 2036 | Optional PBR reflections from existing Freelancer environment cubes and preview control |
| 2060 | Independent BC4/BC5 capability detection and CPU RGTC fallback |
| 2061 | Sun lens glow, jump gate and tradelane effect renderer TODOs |
| 2062 | StarArch lens glow rendering and independent startup/config toggle |
| 2063 | Ignore cubemaps in 2D material texture slots to prevent renderer crashes |
| 2064 | Fade sun lens glow as the sun enters or leaves the camera frustum |
| 2065 | Prioritize frame lights by attenuated contribution near the camera |
| 2066 | Enable PBR materials and surface roughness/metallic maps on skinned DFM meshes |
| 2067 | Keep PBR ambient lighting energy-conserving for metallic materials |
| 2068 | Reject out-of-range transient lights before they consume frame slots |
| 2069 | Guard sun lens-glow fades against invalid durations and frame deltas |
| 2070 | Normalize invalid system-renderer frame deltas before effect updates |
| 2071 | Parse star lens-glow colors as normalized float RGB values |
| 2072 | Prioritize transient effect lights and visible beam geometry within fixed pools; add independent beam, particle, transient-light, and weapon-muzzle-light toggles; document retail flash_size evidence |
| 2073 | Correct dynamic-lighting audit to match attenuated-contribution frame-pool selection |
| 2074 | Reconcile Surface Maps TODOs with implemented metadata, PBR, tangent, and editor paths |
| 2075 | Record the native Wayland NAP startup retest and remaining DFM visual gap |
| 2076 | Distinguish Surface Maps sampler support from pending visual filter-quality checks |
| 2077 | Preserve lgt_range_scale through transient effect light creation without applying unknown semantics |
| 2078 | Mark CubeMap catalog strength integration complete in the renderer plan |
| 2079 | Add a configurable per-frame dynamic-light budget |
| 2080 | Configure the active transient effect-light event budget |
| 2081 | Expose implemented renderer effects and light budgets in the in-game options |
| 2082 | Record current retail MAT and asset-name evidence for height/bump maps |
| 2083 | Show accepted frame-light and active effect-light counts in the debug overlay |
| 2084 | Avoid recurring allocations in renderer frame-time percentile diagnostics |
| 2085 | Record the LightEquipment emitter versus billboard visibility audit |
| 2086 | Reconcile shader-variant and GL-state cache roadmap with source |
| 2087 | Record SystemRenderer zero-size and MSAA target resize handling |
| 2088 | Record missing exception-safe render target and stack restoration |
| 2089 | Add source-level render target exception-path evidence and follow-up |
| 2090 | Record the SystemRenderer forward-pass order and missing pass contract |
| 2091 | Record the static AllShaders cache limit across render-context lifetimes |
| 2092 | Define per-context shader bundle recreation acceptance criteria |
| 2093 | Audit renderer option wiring across config, CLI, menu and runtime consumers |
| 2094 | Derive existing scene and antialias target resource contracts |
| 2095 | Restore render targets and state stacks after draw exceptions |
| 2096 | Restore SystemRenderer graphics state after exceptions |
| 2097 | Load typed jump gate and gate tunnel effect data |
| 2098 | Start the configured jump tunnel interior effect |
| 2099 | Parse and render timed jump gate ring effects |
| 2100 | Render profile-driven gate tunnel geometry and preserve arrival transitions |
| 2101 | Audit Tradelane effect dataflow and asset presence |
| 2102 | Restore randomized particle spread for the Tradelane cube emitter |
| 2123 | Bind resolved environment CubeMaps as cube textures in legacy and PBR materials |
| 2103 | Decouple LightEquipment emission from billboard visibility |
| 2011 (`lancerdecode`) | Native Vorbis EOF/reset handling |
| 2012 (`blurgtext`) | System FreeType without OT-SVG hooks |

Shared integration files may contain several related features; their bundle
owns the complete file delta. Bundles apply in `series` order. Ordinary feature
work may use a focused follow-up patch or regenerate the affected bundle after
clean reconstruction; preserve unrelated deltas and synthetic fixtures.

## Consolidation evidence

`consolidation-2026-10-12.json` records the pinned baselines, previous active
series, preserved documentation history and file hashes before bundling.
The old patch files remain available in Git history at the recorded Client
baseline. Historical patch numbers in runtime reports refer to that history.
The consolidation reduced 192 active patches to 13 before the later focused
renderer and editor patches; the active series now carries those additions and
the original local documentation findings omitted by the earlier port.

Run `python3 scripts/verify-lancer-nexus-overlay.py` to reconstruct and compare
the complete overlay. `scripts/tests/test_verify_overlay.py` checks routing,
pinned baselines, drift rejection and the patch-state recorder. The normal
build applier records only a verified complete overlay; avoid manually copying
source files between branches.

The operator-authorized `/clusterjump <system> <source gate>` implementation
is part of the server operations bundle. It still requires
`command.clusterjump`, Gateway/Coordinator authorization and a reciprocal
jump-gate route.
| 2104 | Update transient-light tests for the configurable per-instance frame budget |
| 2105 | Keep dynamic light emitters behind geometry from leaking unshadowed light |
| 2106 | Export recent CPU frame-pacing samples from the Debug overlay as CSV |
| 2107 | Record renderer and resolution per sample and escape CSV fields |
| 2108 | Audit nonblocking GPU timer-query readiness and pass boundaries |
| 2109 | Add optional asynchronous OpenGL GPU pass timing |
| 2110 | Include asynchronous GPU pass samples in frame profile CSV |
| 2111 | Log built-in shader compilation wall time per bundle and in total |
| 2112 | Count asynchronous GPU sample age by rendered system frame |
| 2113 | Advance asynchronous GPU sample age on every rendered system frame |
| 2114 | Track cubemap estimates and expose known GPU memory counters in the Debug overlay |
| 2115 | Validate OpenGL framebuffer completeness and release failed allocations |
| 2211 | Add scaled target resolution to the reusable separable Gaussian blur |
| 2212 | Expose Bloom blur resolution scale through runtime settings, CLI and Effects options |
| 2213 | Add executable pass interface for Bloom and HDR tone mapping |
| 2214 | Add configurable bilinear Gaussian kernel width for Bloom blur |
| 2215 | Add HDR exposure compensation to tone mapping, settings, CLI and Effects options |
| 2216 | Use linear Rec. 709 luminance for the Bloom extraction threshold |
| 2217 | Show estimated Bloom and tone-map target memory separately in the debug overlay |
| 2218 | Export per-frame AA, Bloom and tone-map target memory estimates in frame profiles |
| 2219 | Retry failed Bloom and blur targets after render-size changes |
| 2220 | Allow sun-tinted ambient above one only in active HDR scene targets |
| 2221 | Record exploratory HDR sun-ambient runtime images and limitations |
| 2222 | Preserve material UV animations in batched asteroid fields |
| 2223 | Wrap material animation time in constant time and guard invalid durations |
| 2224 | Run SMAA inside the common HDR/LDR post-process pass chain |
| 2225 | Record the four-mode HDR/LDR and SMAA runtime comparison |
| 2116 | Estimate active SMAA and MSAA render-target memory |
| 2117 | Record the M01A dark station and ship lighting report |
| 2118 | Apply THN ambient and dynamic lights to shared gameplay lighting, then remove them on cleanup |
| 2119 | Validate story character, costume and THN spot data before spawning |
| 2120 | Diagnose queued room cutscenes and guard malformed reserve lists |
| 2121 | Guard story cutscene character spawning against missing body data and per-character failures |
| 2122 | Add opt-in OpenGL material markers for RenderDoc draw identification |
| 2124 | Record M01A runtime lighting evidence and the limits of the visual comparison |
| 2125 | Document M01A sun lens-glow runtime toggle comparison |
| 2126 | Record initial 300-frame M01A CPU/GPU profile and conditions |
| 2127 | Verify M01A cubemap fix in a fresh NAP-only Release run and update renderer evidence |
| 2128 | Add timing breakdowns to slow server update diagnostics |
| 2129 | Audit sun-colored ambient lighting data paths and acceptance requirements |
| 2130 | Add optional per-object ambient tint from persistent system light colors |
| 2131 | Add sun ambient regression tests and runtime evidence |
| 2132 | Add standalone local-player invulnerability launch option and plan character face texture work |
| 2133 | Add standalone invulnerability hull damage regression tests |
| 2134 | Record exploratory sun ambient NAP runtime images and verification limits |
| 2135 | Add a live in-game toggle for sun-colored ambient lighting |
| 2136 | Apply sun ambient toggle immediately while paused for controlled A/B captures |
| 2137 | Record same-session HI02 sun ambient live-toggle evidence and remaining calibration work |
| 2139 | Port six Codeberg updates for texture safety, model import/export and editor tooling |
| 2140 | Port ScriptRunner safety, log export and shared ContentEdit material mappings |
| 2141 | Contain Lua button callback failures and record the active Client status |
| 2142 | Record the corrected NAP-only M01A ship-light test launch |
| 2143 | Record the M01A explosion particle-toggle finding |
| 2144 | Verify the M01A explosion with fresh current Data/NAP packages and default particle rendering |
| 2145 | Record the sun-ambient color-channel contribution and measurement boundary |
| 2146 | Record the isolated NAP save-start state for sun-ambient testing |
| 2147 | Record corrected NAP-only HI02 sun-ambient startup and diagnostic images |
| 2148 | Register authored persistent fuse-effect lights at object hardpoints |
| 2149 | Record the BW04 NAP-only sun-ambient on/off comparison |
| 2150 | Preserve the live sun-ambient checkbox value when leaving options |
| 2151 | Preserve ambient luminance while applying system sun color |
| 2152 | Verify normal map tangent edge cases under world transforms |
| 2153 | Record luminance-preserving sun ambient runtime A/B and calibration limits |
| 2154 | Preserve the applied sun ambient value when leaving graphics options |
| 2155–2164 | Trace BeamEffect state, owner context, elapsed progress and retail CBeam velocity dispatch |
| 2165 | Add typed SystemRenderer passes, time actual opaque draws, audit render-target attachments, and trace Retail CBeam velocity |
| 2166 | Profile SMAA subpasses and MSAA resolve with asynchronous GPU timers in a NAP-only M01A run |
| 2167 | Audit the HDR, tonemapping, linear-color and AA transition requirements |
| 2168 | Add opt-in HDR scene output and tone mapping across AA paths |
| 2169 | Linearize scene shader outputs before HDR blending and tone mapping |
| 2170 | Add optional quarter-resolution HDR bloom with separable blur |
| 2171 | Configure and validate HDR bloom threshold and strength |
| 2172 | Add bloom threshold and strength controls to Effects options |
| 2173 | Linearize HDR inputs to lit legacy material shaders |
| 2174 | Linearize HDR color inputs before legacy effect composition |
| 2175 | Record NAP-only HDR target data and presentation capture discrepancy |
| 2176 | Diagnose HDR presentation output against the exact source target |
| 2177 | Fix fullscreen HDR and Bloom UV attribute bindings |
| 2178 | Record fixed HDR and Bloom NAP runtime evidence |
| 2179 | Document HDR and default-strength Bloom runtime check |
| 2180 | Document Bloom startup controls |
| 2181 | Add sampleable depth-only render targets |

| 2226 | Diagnose transient effect-light frame candidates and rejection priorities |

| 2227 | Keep visible object lights when their emitter is beyond the camera light radius |
| 2228 | Record transient effect-light frame-selection QA captures and limits |
| 2229 | Align post-processing roadmap status with implemented pass and blur code |
| 2230 | Fix nebula light-slot overflow and preserve directional system-light types |
| 2231 | Record Hi02 directional-light, shadow-pass, and stability runtime evidence |
| 2232 | Apply surface PBR and IBL option changes immediately in gameplay |
| 2233 | Record live PBR/IBL toggles and NAP runtime evidence |
| 2234 | Add GGX-prefiltered cubemap mip metadata and PBR sampling |
| 2235 | Add cosine-convolved diffuse irradiance cubemaps to PBR IBL |
| 2236 | Record LI_ELITE cubemap-preview toggle A/B evidence |
| 2237 | Add RenderDoc debug groups for render passes |
| 2238 | Record marker-enabled NAP runtime smoke |
| 2239 | Add optional SSAO depth and post-processing path |
| 2240 | Reconstruct view-space positions for optional SSAO occlusion |
| 2241 | Record Hi02 directional shadow live-toggle evidence |
| 2242 | Quantify same-session shadow-toggle scene response |
| 2243 | Identify selected shadow light in runtime diagnostics |
| 2244 | Select a directional shadow-map source explicitly |
| 2245 | Record shadow-source INI runtime verification |

| 2246 | Record a tighter same-session directional shadow toggle capture and remaining validation limits |
| 2247 | Add and smoke-test three-scale HDR bloom with per-scale GPU timing and target contracts |
| 2248 | Add validated SSAO radius, strength and occlusion-bias settings and startup controls |
| 2249 | Add live SSAO quality sliders to the in-game Performance options |
| 2250 | Fit the SSAO quality controls in the visible Performance options panel and record runtime proof |
| 2251 | Verify live SSAO radius adjustment and persistence from the Performance options |
| 2252 | Validate post-process resource dependencies and pass lifetimes |
| 2253 | Log structured OpenGL driver diagnostics for renderer failures |
| 2254 | Record the targeted M01A ship-light runtime attempt and remaining evidence gap |

| 2260 | Reconcile the PBR/IBL implementation plan with the active shader and bindings |
| 2261 | Split diffuse PBR irradiance from specular environment reflections |
| 2262 | Correct the documented diffuse IBL implementation status |
| 2263 | Record NAP-backed diffuse IBL A/B on Kusari Fighter |
| 2264 | Restore billboard render state if a draw fails |
| 2265 | Validate post-process subpass resource dependencies at runtime |
| 2266 | Execute main renderer passes through a failure-aware pass runner |
| 2267 | Honor required and optional scene attachment contracts at runtime |
| 2268 | Publish only resources backed by available pass attachments |
| 2269 | Validate attachment store operations against pass resource declarations |
| 2270 | Align static pass validation with optional resource reads |
| 2271 | Declare system pass execution order in the pass descriptors |
| 2272 | Schedule and execute main SystemRenderer passes as a reusable dependency graph |
| 2273 | Reuse SystemRenderer pass graph nodes across frames |
| 2274 | Share the compiled render graph scheduler with post-processing |
| 2275 | Centralize replaceable SystemRenderer target ownership |
| 2276 | Replace SystemRenderer targets transactionally on resize and option changes |
| 2277 | Remove local closure helpers from per-frame render graph compilation |
| 2278 | Reuse simple SystemRenderer frame callbacks |
| 2279 | Apply MaterialAnim UV scale to normal-map tangent frames |
| 2280 | Cache SystemRenderer pass schedules when topology is unchanged |
| 2281 | Reuse frame-clear callbacks across SystemRenderer frames |
| 2282 | Reuse SystemRenderer depth-prepass callbacks across frames |
| 2283 | Reuse opaque and transparent SystemRenderer callbacks across frames |
| 2284 | Reuse SystemRenderer star and nebula callbacks across frames |
| 2285 | Reuse the SystemRenderer antialias resolve callback |
| 2286 | Reuse the SystemRenderer shadow depth callback |
| 2287 | Align render-graph tests with validation messages |
| 2288 | Blend sun color into authored ambient without the dark-only product mix |
| 2296 | Decode PBR albedo texture and diffuse material color separately before multiplication |
| 2297 | Reconcile renderer roadmap with current IBL, bloom, shadow and color-space implementation |
| 2298 | Fix unsupported code-fence language in renderer documentation |
| 2299 | Accept reusable render order buffers with spare capacity |
| 2300 | Record NAP-only RenderGraph intro smoke evidence |
| 2301 | Add FP7 intro renderer feature-matrix evidence |
| 2302 | Add independent legacy environment-map toggle |
| 2303 | Add PBR alpha testing to depth and shadow passes |
| 2304 | Share the sRGB-to-linear conversion between PBR and common color-space shaders |
| 2305 | Record NAP-only PBR map, normal-map and cubemap ModelViewer A/B evidence |
| 2306 | Add HDR DX10 RGBA16F cubemap loading and linear shader sampling |
| 2307 | Clarify cubemap preview residency and switch ModelViewer into Lit mode |
| 2308 | Add headless HDR RGBA16F DDS cubemap regression tests |

| 2309 | Track aliased environment cubemaps once in GPU texture memory diagnostics |

| 2310 | Blend sun-tinted system ambient in linear space for HDR output |

| 2311 | Sample full bloom downsample footprints and retain odd image edges |

| 2312 | Linearize system and nebula frame-clear colors for HDR targets |

| 2313 | Honor legacy vertex tint and material opacity in PBR output |

| 2314 | Stabilize directional shadow projection under sub-texel camera motion |

| 2315 | Use scaled mesh bounds for model visibility and shadow culling |

| 2333 | Render SSAO intermediate targets at local origin |
| 2334 | Make directional shadow bias configurable and validated |
| 2335 | Report the failing stage when fitting a directional shadow camera |
| 2336 | Keep directional shadow fitting stable with the game's long far plane |
| 2337 | Distinguish near-plane and middle-depth shadow fit failures |
| 2338 | Record Hi02 shadow-fit fix and directional bias A/B evidence |
| 2339 | Document soft-particle implementation and outstanding scene acceptance |
| 2340 | Apply depth comparison changes and make depth functions backend-neutral |
| 2341 | Move texture wrap and vertex element enums out of OpenGL constant space |
| 2342 | Record backend-neutral enum and depth-state NAP runtime smoke |

| 2343 | Move SDL screenshot readback behind the render backend interface |

| 2344 | Add SDL_GPU vertex upload, BC5 normal-map sampling, pipeline and pixel readback smoke |
| 2345 | Implement mip and region-aware synchronous OpenGL texture readback |
| 2346 | Add runtime smoke for OpenGL texture mip and region readback |
| 2347 | Validate the configured soft-particle depth fade distance |
| 2348 | Offset soft-particle depth UVs for nonzero viewport origins |
| 2349 | Record a 300-frame Hi02 GPU profile on Intel HD 4600 |
| 2350 | Add SDL_GPU depth and HDR scene-copy smoke coverage |
| 2352 | Apply the system sun ambient tint to nebula ambient overrides |
| 2353 | Render sky spheres against the frame clear depth |
| 2354 | Record the NAP-only sky sphere runtime comparison and verified roadmap result |
| 2356 | Group backend-neutral render contracts and the SDL_GPU indexed FVF3 normal-map smoke |
| 2357 | Render dynamic lights attached to projectile travel effects |
| 2358 | Guard legacy material lighting when dynamic lights are disabled |
| 2359 | Resolve NAP Resource DLLs under EXE for librelancer.ini |
| 2360 | Record the NAP-only dynamic-lighting intro comparison and crash rerun |
| 2361 | Fit the Effects options and prevent HDR/Bloom checkbox hitbox overlap |
| 2362 | Define controlled Intel and RTX renderer performance acceptance profiles |
| 2363 | Capture a 300-frame render profile without displaying the Debug overlay |
| 2364 | Include the initial renderer-option snapshot in frame-profile CSV exports |
| 2365 | Release old full-resolution render targets before resize reallocation |
| 2366 | Record NAP-only resize and restore runtime evidence for render-target replacement |
| 2367 | Add NAP-only M01A visual A/B evidence for the soft-particle toggle |
| 2368 | Remove stale OpenGL imports and refresh the backend boundary audit |
| 2369 | Compact SDL_GPU SPIR-V bindings and serialize original-to-SDL slot maps |
| 2370 | Keep selected PBR shader variants within SDL_GPU's uniform-buffer limit |
| 2371 | Execute the embedded production PBR shader in SDL_GPU and read back its pixel |
| 2372 | Validate production PBR shadow sampling with an SDL_GPU depth-map pixel readback |
| 2373 | Isolate PBR shadow-map sampling with a same-shader SDL_GPU depth A/B |
| 2374 | Make shadow receiver depth mapping explicit across OpenGL and Vulkan |

| 2375 | Verify the shared shadow depth mapping in the NAP-only OpenGL system renderer |

| 2376 | Parse and render configured particle effects for dynamic asteroids |

| 2377 | Record NAP-only dynamic asteroid particle-effect parsing and startup evidence |

| 2378 | Distinguish the empty sun Sph placeholder from StarArch sun and lens-glow rendering |

| 2379 | Distinguish retail Fade 1D sampler settings from the Atmosphere MAT scalar |

| 2380 | Share SDL_GPU shader program decoding and validate compact descriptor remaps |

| 2381 | Audit every built-in shader bundle with the SDL_GPU reader |

| 2382 | Create and release every production SDL_GPU shader stage on the active driver |

| 2383 | Create SDL_GPU graphics pipelines for every production shader variant |

| 2384 | Reconcile HDR cubemap visual acceptance status with the NAP-only A/B evidence |

| 2385 | Preserve FX particle spawning when linked appearance transforms are singular |

| 2390 | Supply production FVF and DFM vertex layouts to SDL_GPU pipeline audits |

| 2391 | Use the production Freelancer FVF declaration in the SDL_GPU PBR draw smoke |

| 2392 | Draw real NAP CMP/VMesh FVF3 geometry through the SDL_GPU production PBR smoke |
| 2393 | Sample real Freelancer MAT diffuse DDS textures in the SDL_GPU PBR VMesh smoke |

| 2394 | Draw complete indexed NAP VMesh material surfaces through the SDL_GPU PBR smoke |
| 2395 | Load and sample real NAP normal, roughness and metallic maps on a VMesh |
| 2396 | Load and draw a skinned DFM with real surface maps through the SDL_GPU smoke using the active NAP provider |
| 2397 | Keep SDL_GPU DFM diagnostic geometry inside Vulkan clip depth and add opt-in framebuffer captures |
| 2398 | Load SDL_GPU VMesh diagnostic inputs through the active NAP provider |
| 2399 | Apply the authored CMP hierarchy transform to the selected SDL_GPU VMesh diagnostic draw |
| 2400 | Select an individual CMP component in the NAP-backed SDL_GPU VMesh smoke |
| 2401 | Normalize source VMesh FVF streams with normals and UVs for SDL_GPU part draws |
| 2402 | Report CMP component VMesh formats when an SDL_GPU part draw cannot be selected |
| 2403 | Allow selected unmapped CMP components in Surface-disabled SDL_GPU runs |
| 2404 | Record NAP SDL_GPU CMP part transform Surface-map A/B evidence |
| 2423 | Record repeated full-quality renderer profiles with NAP-only provenance |
| 2424 | Capture cumulative dropped simulation ticks in renderer profile CSVs |
| 2425 | Document the local invulnerability option in renderer smoke evidence |
| 2426 | Resolve diffuse textures from embedded CMP libraries in SDL_GPU diagnostics |
| 2427 | Cover ambient-only material lighting without a source-light owner |
| 2428 | Pass selected light indices directly to material shader binding |
| 2429 | Grow transparent command and sort buffers past the fixed scene limit |
| 2430 | Capture transparent command and vertex draw-call counts in frame profiles |
| 2431 | Record an all-render-options NAP runtime profile and performance evidence |
| 2432 | Arm a renderer profile for paused F9 capture, route F1 around UI keyboard focus, and record NAP-only evidence |

| 2445 | Include expected and archive versions in NAP manifest mismatch errors |

| 2446 | Remove avoidable LINQ allocations from renderer frame and buffer paths |

| 2447 | Record the offscreen SDL_GPU production pipeline audit |
| 2448 | Route DetailMap materials with metallic/roughness data through the PBR shader while preserving legacy fallback |
| 2449 | Route Masked2 detail maps through PBR while preserving alpha selection, tile rates and the second sampler |
| 2450 | Route IllumDetailMap through PBR while preserving its alpha-weighted illumination layer and feature flags |
| 2451 | Route DetailMap2Dm1Msk2Pass through PBR while preserving its diffuse-alpha detail mask |
| 2452 | Record current SDL_GPU PBR material pipeline coverage and the OpenGL NAP capture limit |
| 2453 | Include NAP manifest identity and resolved paths in package version mismatch errors |
| 2454 | Record NAP stage package verification and distinguish stale app manifests from display startup failures |
| 2455 | Route DetailMap MAT normal maps through the lit PBR shader and cover the routing gate |
| 2456 | Remove unsupported Atmosphere Fade behavior speculation and record binary scan limits |
| 2457 | Cover MAT normal-map PBR routing for all specialized detail-map materials |
| 2458 | Preserve asteroid LOD fades in PBR draws and reset per-command material fade state |
| 2459 | Bind the legacy Nomad BT facing-gradient sampler with compatibility fallbacks |

| 2460 | Reject render-graph callback mutation and reentrant execution |

| 2461 | Split renderer CPU profiles into update and draw plus GPU submit time |

| 2462 | Record Hi02 PBR and HDR runtime captures on Mesa llvmpipe with NAP-only provenance |
| 2463 | Apply linear nebula fog and XYZ view distances to PBR and legacy materials |
| 2464 | Record NAP-only PBR and legacy nebula render captures with explicit visual limits |
| 2465 | Record the NAP version mismatch diagnosis and successful current manifest recheck |
| 2466 | Record paired Hi02 normal-map option captures and visual limits |
| 2467 | Avoid redundant asteroid exclusion-zone and cube-distance work during rendering |
| 2468 | Serialize asteroid culling tasks before reusing shared result buffers |
| 2469 | Record current NAP-only Hi02 runtime and asteroid profile after culling changes |

| 2470 | Record Freelancer main-executable atmosphere registration trace and remaining Fade uncertainty |
| 2471 | Extract SDL_GPU device lifetime ownership for the renderer backend |
| 2472 | Reuse checked SDL_GPU device ownership in the production pipeline audit |
| 2473 | Add sRGB transfer and alpha regression coverage for HDR color handling |
| 2474 | Record Hi02 opaque and transparent GPU pass hotspots with measurement limits |
| 2475 | Add opaque and transparent renderer drawcall group counters to profiles |
| 2476 | Attribute transparent renderer drawcalls to scene, asteroid, nebula, effect, billboard and fallback groups |
| 2477 | Split transparent object drawcalls by model, renderer type and batched beams |
| 2478 | Map SDL3-offscreen NVE7 profiles to Quadro K1100M and correct renderer evidence |
| 2479 | Reuse particle child-effect update scratch collections |
| 2480 | Record NAP-only particle child-effect runtime and baseline limits |
| 2481 | Cull projectile particle effects outside the camera frustum |
| 2482 | Profile projectile effect culling candidates, finite bounds and skipped draws |
| 2483 | Compute conservative bounds for live particles in unbounded effects |
| 2484 | Record live projectile-effect culling bounds and profile evidence |
| 2485 | Skip redundant square-root work while measuring conservative projectile-effect bounds |
| 2486 | Skip CPU work for fully transparent particles before GPU submission |
| 2487 | Preflight active NAP snapshots before runtime launch |
| 2488 | Fix front-facing PBR spotlight attenuation direction |
| 2489 | Add an SDL_GPU pixel probe for production PBR spotlights |
| 2490 | Align PBR uniform layout with compiled SPIR-V |
| 2491 | Record Hi02 live render after PBR uniform alignment |
| 2492 | Verify PBR alpha blending and legacy material opacity routing |
| 2493 | Record M01A retail explosion transient-light runtime evidence |
| 2494 | Audit retail weapon muzzle-light configuration and hpfire coverage |
| 2495 | Add weapon muzzle-light budget diagnostics |
| 2496 | Expose renderer options in freelancer.ini |
| 2497 | Cover renderer freelancer.ini option completeness |
| 2498 | Document the retail BeamBolt flash-size limits and open verification |
| 2499 | Record retail lens-flare parser and runtime gap |
| 2500 | Implement the retail-configured Sun lens-flare bead renderer |
| 2501 | Correct PBR feature masks in skinned DFM shader selection tests |
| 2502 | Align FreelancerIni regression expectations with EXE support paths |
| 2503 | Record SDL_GPU skinned DFM NAP probe on RTX 5060 |
| 2504 | Fix unsupported `text` code-fence language in renderer documentation |
| 2505 | Link the skinned DFM GPU NAP probe from the renderer roadmap |
| 2506 | Parse NVIDIA OpenGL version strings and record RTX 5060 runtime profiling |
| 2507 | Record Windows x64 Wine renderer runtime probe and acceptance limits |
| 2508 | Record production PBR GPU color and blend fixtures |
| 2509 | Expose the soft-particle renderer toggle in live Effects options |
| 2510 | Add a Soft Particles depth-fade distance control for visual calibration |
| 2511 | Compare production PBR linear HDR and sRGB LDR GPU readbacks |
| 2512 | Record live NAP capture of a retail transparent co-base material |
| 2513 | Compare retail and opaque co-base material output in a live NAP scene |
| 2514 | Qualify co-base opacity A/B with inconclusive RTX 5060 hardware results |
| 2515 | Verify large co-base Root alpha on RTX 5060 with a controlled NAP capture |
| 2516 | Trace FP7 blue station patches to Cityscape mesh material groups |
| 2517 | Isolate the FP7 blue station surface to the Freeport CMP object |
| 2518 | Trace the FP7 blue patch to Freeport Root material CRCs |
| 2527 | Record live legacy environment-map UI verification and the remaining renderer A/B gate |
| 2528 | Record paused legacy environment-map captures and their limits |
| 2529 | Add a live legacy environment-map toggle to the LancerEdit ModelViewer |
| 2530 | Record same-session legacy environment-map ModelViewer A/B on RTX 5060 |
| 2531 | Test directional shadow receiver and alpha-cutout shader contracts |
| 2532 | Include alpha-tested cutout materials in directional shadow casters |
| 2533 | Record current Release Hi02 shadow-map status and timing on RTX 5060 |
| 2534 | Record Li01 shadow runtime and NAP alpha-caster target on RTX 5060 |
| 2535 | Record station-visible Li01 shadow runtime and qualify the ON/OFF capture pair |
| 2536 | Record same-save Li01 shadow comparison and investigate unexpected lighting delta |
| 2537 | Qualify same-pose Li01 shadow comparison with transient lights disabled |
| 2538 | Render alpha-cutout casters inline in depth-only passes |
| 2539 | Record fresh post-build Li01 shadow captures and their limits |
| 2540 | Verify production PBR alpha-cutout depth casters against shadow receivers |
| 2541 | Add cascaded directional shadows and update the PBR smoke |
| 2547 | Consolidate shadow receiver diagnostics, texture binding and RTX validation |
| 2553 | Warn locally on entry to atmosphere, radiation and sun death zones |
| 2554 | Bundle REA atmosphere trace, Atka approach captures and NAP sun-zone boundary verification |
| 2555 | Record adaptive shield, MMO chat and planetary bank design TODOs plus shield audit |
| 2556 | Record shield-hit parity gap and linked-shield uncertainty |
| 2557 | Record Atka atmosphere approach capture and expanded Retail Fade REA trace |
| 2558 | Record Retail SpaceDust zone transition and atmosphere-immersion REA evidence |
| 2559 | Render zone and system SpaceDust with Retail scaling and edge transitions |
| 2560 | Keep system SpaceDust active alongside zonal effects |
| 2561 | Trace Retail space dust detail control callback and open C# setting parity |
| 2562 | Confirm Retail space dust detail default and retain unresolved range |
| 2563 | Persist and apply Retail SpaceDust detail threshold and system scaling |
| 2564 | Record Patch 2563 NAP runtime smoke and active-manifest evidence |
| 2565 | Record non-default SpaceDust detail runtime comparison and correct evidence status |
| 2566 | Match Retail system SpaceDust detail interpolation |
| 2567 | Correct renderer roadmap after Retail SpaceDust blend reconstruction |
| 2568 | Record Retail SpaceDust zone dispatch and unresolved weight boundary |
| 2569 | Trace Retail AtmosphereMaterial render-state binding and retain unresolved Fade semantics |
| 2570 | Compare Retail and C# particle appearance properties, preserving the unverified Fade curve |
| 2571 | Trace Retail particle rotation flags and retain unresolved runtime behavior |
| 2572 | Trace Retail particle flag storage and bound the runtime-consumer gap |
| 2573 | Trace Retail particle flag property-dispatch slots |
| 2574 | Match Retail lens-flare radius and color-alpha factors |
| 2575 | Quantize Retail lens-flare vertex colors to RGBA bytes |
| 2576 | Separate Retail sampled flare visibility from lens-glow frustum fade |
| 2577 | Confirm Retail lens-flare center-fade curve and qualify radius-factor inference |
| 2578 | Add two-second lens-flare radius suppression with Retail scene-query timing |
| 2579 | Document Retail sun scene-query update boundary and verified fade arithmetic |
| 2580 | Match Retail asteroid-field zone checks in sun-lens-flare occlusion |
| 2581 | Match Retail sphere and ellipsoid zone-intersection boundary semantics |
| 2582 | Identify Retail Nebula zone registry and trace probe-visibility update path |
| 2583 | Match Retail sun-zone query endpoints, family order and fade scope |
| 2584 | Use Retail per-star sun-zone fade durations |
| 2585 | Reconstruct Retail sun visibility from partial scene probes |
| 2586 | Match sun-probe aspect ratio and center sample |
| 2587 | Consolidate Retail atmosphere, sun-probe and environmental-zone parity work |
| 2588 | Record Retail Atka and planetflare atmosphere visual-parity gaps |
| 2589 | Make standalone space-frame captures deterministic for particle comparisons |
| 2590 | Register StarArch flare texture shapes and verify the EW06 lens-flare toggle at runtime |
| 2591 | Document Retail sun-probe projection cutoff and shared detail input |
| 2592 | Correct renderer plan to mark UI, depth-of-field and cutscene blur as unimplemented |
| 2593 | Smooth sun lens-flare visibility with per-probe Retail fade state |
| 2594 | Correct lens-flare audit after per-probe visibility history |
| 2595 | Document sun-probe occluder QA confound |
| 2596 | Document controlled sun-probe ship occluder and remaining runtime evidence gap |
| 2597 | Add sun-probe ray-hit capture diagnostics and update controlled occluder evidence |
| 2598 | Document negative encounter-density experiments for repeatable sun-probe occlusion |
| 2599 | Document deterministic Solar-collider sun-probe occlusion evidence |
| 2600 | Document Retail sun-probe collision candidate qualification and Client parity gap |
| 2601 | Verify Retail sun-probe numeric collision-filter operands from PE data |
| 2602 | Identify Retail sun-probe field as CObject class mask, not flags |
| 2603 | Map Retail sun-probe contextual Solar and Ship class values |
| 2604 | Ignore the current sun collider in its own lens-flare probe visibility |
| 2605 | Record current-Sun self-hit runtime confirmation |
| 2606 | Document Retail sun-probe multi-hit candidate API gap |
| 2607 | Correct Retail sun-probe contextual class-mask interpretation |
| 2608 | Document guarded Retail Ship context view-marker evidence |
| 2609 | Cross-check Retail third-person view marker offset |
| 2610 | Document particle motion blur scope separately from camera blur |
| 2611 | Record Atka soft-particle smoke and update renderer roadmap |
| 2612 | Document soft-particle beam coverage and projectile fade gap |
| 2613 | Apply soft-particle depth fade to projectile beams |
| 2614 | Record projectile-beam visual QA and depth-fade comparison limits |
| 2615 | Document Retail single-player zone-damage import boundary |
| 2616 | Protocol contracts and compatibility coverage for durable guild/alliance management |
| 2617 | In-game guild and alliance management backed by Gateway sessions and SQL membership |
| 2618 | Typed V1 contracts for scoped MMORPG chat send and cursor-based reads |
| 2619 | Register the MMORPG chat Protocol contract patch |
| 2620 | Connect Gateway chat to the Client and add channel-colored history filters |
| 2621 | Register the Gateway-backed in-game MMORPG chat patch |
| 2622 | Protocol contracts and membership summaries for durable parties |
| 2623 | Party management and chat, persistent channel/color settings, in-game RGBA color commands and exact-name whispers |
| 2624 | Register the Party Protocol and Client chat integration patches |
| 2625 | Reply to the latest incoming Whisper with `/r` or `/reply` |
| 2626 | Choose Whisper recipients from guild, party and recent incoming contacts |
| 2627 | Filter the chat Whisper contact list by character name |
| 2628 | Ensure the current Client Protocol assembly wins in clustered LLServer builds |
| 2629 | Include WattleScript source locations when an in-game UI scene fails |
| 2630 | Add guild and alliance access to the multiplayer base HUD |
| 2631 | Fix guild and alliance list selection and invitation response controls |
| 2632 | Bind the Social Manager HUD buttons directly to their window |
| 2633 | Use WattleScript string concatenation in Social Manager |
| 2634 | Render a procedural exterior surface for objects linked to planetary ring zones |
| 2635 | Render planetary ring detail tiles, distance fades and drifting cloud puffs |
| 2636 | Adopt upstream contact reticle picking, selection diagnostics and Blender import flags |
| 2637 | Record retail and NAP Tradeline asset comparison |
| 2638 | Record Tradeline retail-texture runtime smoke result and remaining visual comparison gap |
| 2639 | Apply configured chat-channel filters to the HUD transcript and age hidden messages safely |
| 2640 | Preserve an all-disabled chat filter across Client restarts |
| 2641 | Start Gateway chat polling after login assignment initializes the Client session |
| 2642 | Skip expired chat messages before applying the HUD transcript limit |
| 2643 | Synchronize Protocol validation documentation |
| 2644 | Honor Gateway chat rate-limit retry delays |
| 2645 | Fix transfer reconnect test fixture initialization |
| 2646 | Test chat cursor continuity across transfer reconnects |
| 2647 | Consolidate guild/alliance role management, visual refresh, insignias and optional-list guards |
| 2649 | Report a transfer reconnect failure when the target is offline |
| 2651 | Exercise the session return-to-menu decision after a failed transfer reconnect |
| 2652 | Keep the chat contact list compatible with WattleScript syntax |
| 2653 | Improve social manager contrast, type scale and action spacing |
| 2654 | Clear stale invitation selection after social membership changes |
| 2655 | Redesign guild and alliance management cards and add insignia icons |
| 2656 | Refine guild and alliance management UI with contextual status and purpose icons |
| 2657 | Report event participant presence from authenticated, live Gateway leases with HTTP and lease matching tests |
| 2658 | Supply the handler required by the transfer reconnect test fixture |
| 2659 | Add dedicated guild, alliance and invitation icons to social manager rows |
| 2660 | Reference the Client Protocol directly from the Client test project |
| 2665 | Document Retail asteroid band behavior and remaining renderer gaps |
| 2666 | Document Retail asteroid exclusion behavior and Client source gaps |
| 2667 | Trace Retail asteroid exclusion loader and billboard density setup |
| 2668 | Apply asteroid-zone empty-cube frequency to rendered and physical cubes |
| 2669 | Respect Retail asteroid dynamic-exclusion flags and distance cutoff |
| 2670 | Trace Retail asteroid exclusion callsites and record unresolved billboard dispatch |
| 2671 | Apply Retail asteroid billboard exclusion zones |
| 2672 | Normalize Retail global billboard count and document exclusion query behavior |
| 2673 | Apply Retail billboard density-zone precedence |
| 2674 | Apply Retail common-asteroid exclusion density |
| 2675 | Correct Retail asteroid evidence and TODO wording |
| 2676 | Document Retail client-asteroid cutoff follow-ups |
| 2677 | Guard asteroid billboard fades against invalid ranges |
| 2678 | Skip asteroid billboards when their texture is unavailable |
| 2679 | Trace Retail dynamic-asteroid particle field |
| 2680 | Match Retail empty-cube frequency priority |
| 2681 | Correct Retail client-asteroid cutoff evidence |
| 2682 | Trace Retail exclusion-band render data |
| 2683 | Render zoned asteroid exclusion bands |
| 2684 | Partition asteroid-band draw ranges |
| 2685 | Use dedicated icons in social manager rows |
| 2686 | Refresh asteroid-field implementation audit |
| 2687 | Synchronize the compiled interface bundle |
| 2688 | Register ImageFile for dynamically generated social rows |
| 2689 | Record the social manager icon NAP runtime smoke |
| 2690 | Age chat messages with session update |
| 2691 | Retry transient character snapshot writes |
| 2692 | Reject event presence without an active Gateway lease token |
| 2693 | Record the Retail asteroid-band fade data flow and required visual comparison |
| 2694 | Audit resource-allocation prerequisites for backend-neutral render graphs |
| 2695 | Inventory Retail asteroid-band fade profiles for controlled comparisons |
| 2696 | Apply Retail asteroid-band fade curves and correct band height |
| 2697 | Introduce typed logical resources for render-graph contracts |
| 2698 | Migrate render-graph dependency analysis to typed resource sets |
| 2699 | Declare backend-neutral render-resource allocation requirements |
| 2700 | Separate resolved scene and post-process color resources |
| 2701 | Schedule post-process stages in the SystemRenderer frame graph |
| 2702 | Schedule SMAA GPU subpasses as individual frame-graph actions |
| 2703 | Analyze conservative render-resource lifetimes and alias candidates |
| 2704 | Schedule Bloom extraction and blur subpasses in the frame graph |
| 2705 | Plan backend-neutral slots for compatible transient render resources |
| 2706 | Allocate SMAA attachments from the render-resource target plan |
| 2707 | Correct Bloom resource extent resolution |
| 2708 | Allocate Bloom frame targets through the resource plan |
| 2709 | Record Bloom frame-graph OpenGL NAP runtime smoke |
| 2710 | Verify render-resource target cleanup after injected allocation failure |
| 2711 | Handle backend render-target allocation failures in Bloom |
| 2712 | Record native Intel Bloom frame and NVIDIA startup attempt |
| 2713 | Test Bloom frame-graph fallback on backend target allocation failure |
| 2714 | Cancel stale GPU retirement callbacks after failed submissions |
| 2715 | Allocate the directional shadow atlas through the render-resource plan |
| 2716 | Allocate the soft-particle depth target through the render-resource plan |
| 2717 | Allocate the SSAO depth target through the render-resource plan |
| 2718 | Record graph-allocated depth targets in the NAP runtime smoke |
| 2719 | Route typed depth-target failures through the SSAO fallback |
| 2720 | Test antialias target fallback after injected allocation failures |
| 2721 | Record remaining direct postprocess target allocations |
| 2722 | Allocate the SSAO output through the render-resource plan |
| 2723 | Route standalone Bloom execution through planned targets |
| 2724 | Allocate antialias resolve and tone-map outputs through the plan |
| 2725 | Allocate antialias scene color and depth through the plan |
| 2726 | Allocate the multisample scene target through the plan |
| 2727 | Wait for GPU completion before replacing renderer targets |
| 2728 | Add native OpenGL MSAA resize and resolve smoke |
| 2729 | Verify OpenGL HDR MSAA resolve and tone mapping in the native smoke |
| 2730 | Verify actual SDL window resizing in the OpenGL render-target smoke |
| 2731 | Verify HDR MSAA and tone mapping across target resize sizes |
| 2732 | Record the renewed retail atmosphere Fade trace |
| 2733 | Clarify the unresolved retail BeamBolt scale argument |
| 2734 | Record the Retail-NAP renderer runtime smoke |
| 2735 | Trace the Retail BeamBolt scale value to object fields |
| 2736 | Retire replaced soft-particle depth target before allocation |
| 2737 | Record the soft-particle full-renderer resize smoke |
| 2738 | Establish SDL_GPU upload, window, and command-buffer ownership |
| 2739 | Audit the SDL_GPU render-context contract and integration sequence |
| 2740 | Defer SDL_GPU resource retirement until queue fences complete |
| 2741 | Own SDL_GPU resource handles until their retirement fences complete |
| 2742 | Track SDL_GPU texture metadata and defer fixture texture release |
| 2743 | Own typed SDL_GPU buffers through their queue completion fences |
| 2744 | Track compressed DDS mip chains as owned SDL_GPU textures |
| 2745 | Validate SDL_GPU uniform pushes against reflected shader slots |
| 2746 | Map reflected SDL_GPU uniform bindings to push slots |
| 2747 | Drive SDL_GPU PBR uniform pushes from reflected bindings |
| 2748 | Record reflected SDL_GPU uniform block sizes in shader metadata |
| 2749 | Cache and push size-aware SDL_GPU uniform blocks |
| 2750 | Implement SDL_GPU IShader ownership and uniform pushes |
| 2751 | Own SDL_GPU graphics pipelines through queue retirement |
| 2752 | Translate SDL_GPU graphics state |
| 2753 | Cache SDL_GPU graphics pipelines |
| 2754 | Record SDL_GPU render passes |
| 2755 | Bind SDL_GPU samplers by reflection |
| 2756 | Serialize typed SDL_GPU resource bindings |
| 2757 | Translate SDL_GPU primitive topology |
| 2758 | Own SDL_GPU frame acquisition and submission |
| 2759 | Separate SDL_GPU descriptor and resource slots |
| 2760 | Bind paired SDL_GPU separate samplers by reflection |
| 2761 | Set valid disabled SDL_GPU blend factors |
| 2762 | Use readable color targets for SDL_GPU production smoke readback |
| 2763 | Probe uploaded SDL_GPU copy-source texture data |
| 2764 | Exclude cluster-only Events presence tests from standalone builds |
| 2765 | Bind SDL_GPU sampled textures as combined image samplers |
| 2766 | Match SDL_GPU copy fixture smoke expectation to its source |
| 2767 | Compile production PBR samplers as combined SDL_GPU bindings |
| 2768 | Use combined sampled-image bindings across renderer shaders |
| 2769 | Record SDL_GPU Vulkan pipeline audit and remaining gaps |
| 2770 | Audit SDL_GPU pipelines in Base postprocessing shaders |
| 2771 | Bind SMAA textures with per-resource SDL_GPU samplers |
| 2772 | Share SDL_GPU buffer creation and staging uploads |
| 2773 | Dispose renderer backends and native contexts |
| 2774 | Enforce SDL_GPU resource device ownership |
| 2775 | Implement SDL_GPU frame sessions, texture uploads and pipeline state |
| 2776 | Bind SDL_GPU texture wrappers to reflected samplers |
| 2777 | Add SDL_GPU offscreen render-target sessions |
| 2778 | Blit SDL_GPU offscreen targets in-frame |
| 2779 | Select SDL_GPU depth formats per device |
| 2780 | Match SDL_GPU pipeline depth formats to attachments |
| 2781 | Translate SDL_GPU stencil pipeline state |
| 2782 | Enable SDL_GPU depth-only draw passes |
| 2783 | Add SDL_GPU cubemap texture uploads |
| 2784 | Resolve SDL_GPU engine texture slots |
| 2785 | Provide SDL_GPU texture slots to frame sessions |
| 2786 | Preserve SDL_GPU sampler-unit metadata in shader bundles |
| 2787 | Validate SDL_GPU sampler-slot metadata in shader bundles |
| 2788 | Blit SDL_GPU targets into the active swapchain frame |
| 2789 | Add SDL_GPU multisample targets and resolve textures |
| 2790 | Smoke SDL_GPU multisample resolve readback and swapchain blit |
| 2791 | Fix sampler-slot metadata for GL-less combined-image bundles |
| 2792 | Bind SDL_GPU separate image/sampler pairs from engine slots |
| 2793 | Record SDL_GPU offscreen passes in the swapchain frame |
| 2794 | Apply SDL_GPU frame state and reuse swapchain depth attachments |
| 2795 | Implement SDL_GPU scissored framebuffer clears |
| 2796 | Add SDL_GPU range-aware storage-buffer binding and streaming |
| 2797 | Bind SDL_GPU read-only storage images by engine texture slot |
| 2798 | Create SDL_GPU graphics storage-read textures explicitly |
| 2799 | Centralize SDL_GPU texture creation by access mode |
| 2800 | Implement the SDL_GPU render-context contract over swapchain frames |
| 2801 | Render SDL_GPU screen frames through an owned presentation target |
| 2802 | Add experimental SDL_GPU Vulkan client selection |
| 2803 | Record Steam Runtime SDL_GPU MSAA and swapchain-blit smoke |
| 2804 | Validate live SDL_GPU context presentation and screenshot readback |
| 2805 | Fix SDL_GPU HDR copy smoke readback probe overlap |
| 2806 | Add SDL_GPU HDR clear-versus-draw copy control |
| 2807 | Match SDL_GPU smoke UV input to Freelancer FVF layout |
| 2808 | Verify live SDL_GPU textured Renderer2D draws |
| 2809 | Verify SDL_GPU system-font glyph rendering |
| 2810 | Verify SDL_GPU mixed-style rich-text spans |
| 2811 | Apply SDL_GPU postprocess state and fix SMAA output UVs |
| 2812 | Verify SDL_GPU HDR, Bloom and SSAO postprocess passes |
| 2813 | Verify SDL_GPU SSAO depth occlusion with synthetic geometry |
| 2814 | Smoke SDL_GPU window minimize, clear and restore |
| 2815 | Smoke OpenGL window minimize, clear and restore |
| 2816 | Record SDL3 OpenGL renderer lifecycle and migration checkpoint |
| 2817 | Verify SDL3 OpenGL Renderer2D and audit SDL3 data/audio migration |
| 2818 | Bundle the SDL3 Linux x64 runtime |
| 2819 | Resolve packaged SDL3 from apphost and managed-assembly x64 directories |
| 2820 | Register native DLL resolution on Windows and filter platform mappings |
| 2821 | Add an isolated SDL3 audio device and stream output smoke |
| 2822 | Feed decoded Freelancer PCM through chunked SDL3 audio streams |
| 2823 | Fix legacy spotlight facing |
| 2824 | Verify legacy spotlight output with production readback |
| 2825 | Run the live SDL_GPU context smoke offscreen |
| 2826 | Stream decoder output incrementally into SDL3 audio |
| 2827 | Verify SDL3 audio decoder looping |
| 2828 | Verify SDL3 multistream audio mixing |
| 2829 | Use SDL3 IOStream for filesystem reads |
| 2830 | Verify SDL3 audio stream gain and mute |
| 2831 | Report SDL_GPU BC texture capabilities |
| 2832 | Preserve SDL_GPU window state when claiming the window fails |
| 2833 | Document SDL3 data and audio migration TODOs |
| 2834 | Enable SDL_GPU anisotropic samplers |
| 2835 | Correct OpenAL listener and source vectors |
| 2836 | Deduplicate SDL_GPU sampler cache entries |
| 2837 | Refresh SDL3 migration and renderer status |
| 2838 | Use SDL3 streams for archive and audio files |
| 2839 | Use SDL3 IO for Data file readers |
| 2840 | Record SDL3 OpenGL context probe comparison |
| 2841 | Record SDL3 data IO benchmark and audio status |
| 2842 | Use SDL3 IOStream for active NAP payloads |
| 2843 | Route active NAP manifest reads through the selected stream provider |
| 2844 | Route non-spatial one-shot effects through SDL3 audio streams |
| 2845 | Enable the SDL3 Linux ALSA audio driver in native builds |
| 2846 | Route mono spatial one-shot effects through SDL3 |
| 2847 | Spatialize stereo one-shot effects through SDL3 |
| 2848 | Stream looping SFX through SDL3 in bounded chunks |
| 2849 | Stream music through SDL3 with decoder and crossfade support |
| 2850 | Recover SDL3 audio playback after device loss |
| 2851 | Fit SDL_GPU shaders within uniform limits and ignore empty text atlas uploads |
| 2852 | Clear disposed textures when restoring material state |
| 2853 | Add SDL_GPU no-cull diagnostic override |
| 2854 | Preserve sound priority when SDL3 audio reaches its voice limit |
| 2855 | Trace SDL_GPU frame draw calls by target and shader pair |
| 2856 | Apply current render state before SDL_GPU vertex-buffer draws |
| 2857 | Bind inactive legacy Basic material samplers for SDL_GPU |
| 2858 | Reconcile SDL3 migration and renderer status |
| 2859 | Identify missing SDL_GPU texture bindings by shader stage |
| 2860 | Bind particle texture when soft-particle depth is inactive |
| 2861 | Record SDL_GPU material-state runtime fix |
| 2862 | Log OpenGL indexed-draw state on failure |
| 2863 | Record SDL3 AudioManager Debug runtime rerun |
| 2864 | Log OpenGL index-buffer state on draw failure |
| 2865 | Log failing OpenGL index values |
| 2866 | Log OpenGL vertex-buffer state on draw failure |

| 2867 | Log the render material when an OpenGL draw fails |
| 2868 | Allow a diagnostic OpenGL BaseVertex fallback run |
| 2869 | Log complete OpenGL vertex attributes and geometry mode on draw failure |
| 2870 | Log active shader attributes on OpenGL draw failure |
| 2871 | Capture OpenGL shader validation status on draw failure |
| 2872 | Identify OpenGL sampler-unit conflicts on draw failure |
| 2873 | Preserve DXC combined-image bindings in OpenGL sampler metadata |
| 2874 | Record required render-pass write validation as complete in the roadmap |
| 2875 | Use SDL3 IOStream for client input-map reads and writes |
| 2876 | Rebuild shader bundles when the compiler toolchain changes |
| 2877 | Preserve backend-specific screenshot readback row orientation |
| 2878 | Use SDL3 IOStream for save and INI file access |
| 2879 | Use SDL3 IOStream for client save, THN and interface loads |
| 2880 | Use SDL3 IOStream for client version metadata |
| 2881 | Use SDL3 IOStream for Linux and macOS font reads |
| 2882 | Clarify SDL3 system-default audio migration status |
| 2883 | Use SDL3 IOStream for synchronous LancerEdit file access |
| 2884 | Use SDL3 IOStream for client screenshot and profile outputs |
| 2885 | Use SDL3 IOStream for content editor file access |
| 2886 | Use SDL3 IOStream for CLI asset inputs and script cache |
| 2887 | Use SDL3 IOStream for SDL_GPU smoke captures |
| 2888 | Use SDL3 user Pictures folder for screenshots |
| 2889 | Use SDL3 base path for portable client data |
| 2890 | Reconcile SDL3 data-access and audio migration status |
| 2891 | Use SDL3 filesystem metadata and directory creation for client data folders |
| 2892 | Reconcile stale SDL3 migration statements in the renderer roadmap |
| 2893 | Record a fresh SDL_GPU offscreen renderer-context smoke |
| 2894 | Record SDL3 OpenGL/Vulkan X11 render-context comparison and ICD resize findings |
| 2895 | Report logical, pixel and drawable sizes when SDL3 renderer smoke resize times out |
| 2896 | Use SDL3 path metadata for client data file-existence checks |
| 2897 | Update the ambient-light test for the HDR-aware SetLights signature |
| 2898 | Smoke SDL3 device rebinding with active loop and music streams |

| 2902 | Finish SDL3 data access and preserve OpenAL HRTF in automatic audio backend selection |
| 2903 | Merged into active patch 2902: Use SDL3 for recursive SysFolder cache enumeration while preserving reparse-point handling |
| 2904 | Merged into active patch 2902: Reset OpenAL loopback source between spatial panning probe samples |
| 2905 | Merged into active patch 2902: Measure the SDL3/OpenAL Soft spatial panning curve across a broad angle sweep |
| 2906 | Merged into active patch 2902: Preserve OpenAL HRTF in automatic audio backend selection |





| 2903 | Correct OpenAL integer-query ABI and single-value probe buffer counts |

| 2904 | Identify the actual OpenAL implementation in spatial parity measurements |

| 2905 | Trace stereo pan differences to OpenAL Soft 1.23.1 pairwise rendering |

| 2906 | Align SDL3 spatial stereo gains with OpenAL basic pairwise decoding |

| 2907 | Extend stereo parity measurements to rear and elevated sources |

| 2908 | Check rotated listener stereo parity with a bounded runtime assertion |

| 2909 | Exercise Doppler approach, recession and shared-motion invariants |

| 2910 | Compare Doppler pitch predictions with rendered OpenAL sine frequencies |

| 2911 | Measure SDL3 Doppler frequencies from actual postmix output |

| 2912 | Size SDL3 loop queues using the active Doppler-adjusted pitch |

| 2913 | Exercise active Doppler loop queue expansion through AudioManager |

| 2914 | Reconcile audio acceptance TODOs with spatial, Doppler and loop evidence |

| 2915 | Verify SDL3 voice saturation and strict priority replacement at runtime |

| 2916 | Correct stereo 8-bit PCM format selection and cover supported mappings |

| 2917 | Query native live SDL3 category gains on the audio thread |

| 2918 | Validate category isolation, zero-volume floors and master device gain |

| 2919 | Exercise three sequential SDL3 music entries through natural completion |

| 2920 | Add matched LDR settings to OpenGL and SDL_GPU context probes |

| 2921 | Read back the OpenGL backbuffer immediately after SMAA presentation |

| 2922 | Read the SMAA output texture before the OpenGL presentation blit |

| 2923 | Set opaque blending explicitly for the final SMAA neighborhood pass |

| 2924 | Read back OpenGL during the SMAA draw and label the scene input accurately |

| 2925 | Fix OpenGL SMAA presentation viewport and backend-specific UV orientation |

| 2926 | Record SDL3 X11 minimize/restore smoke evidence and limits |

| 2927 | Parameterize SMAA quality in the render-context smoke |

| 2928 | Record matched-LDR runtime smokes for all four SMAA presets |

| 2929 | Record NVIDIA Vulkan matched-LDR SMAA preset smokes |

| 2930 | Measure SMAA diagonal-edge blend coverage in render-context smokes |

| 2931 | Restrict SMAA blend coverage to the synthetic diagonal edge |

| 2944 | Diagnose SMAA coverage with cross-backend render-context readbacks |

| 2945 | Apply backend UV orientation consistently to all SMAA passes |

| 2946 | Record SMAA orientation correction and cross-backend smoke results |

| 2947 | Record fresh matched-LDR SMAA context runs on Mesa and NVIDIA |

| 2948 | Close tangent handedness and 16-bit index boundary coverage |

| 2949 | Close Surface Maps parser, indexing and residency implementation TODOs |

| 2950 | Force and read back the OpenGL RGTC CPU fallback |

| 2951 | Verify VMesh UV1 MaterialAnim with a real SDL_GPU NAP draw |

| 2952 | Verify skinned DFM UV1 MaterialAnim with a real SDL_GPU NAP draw |

| 2953 | Audit retail CMP MaterialAnim MAKeys data and correct the renderer TODO |

| 2961 | Sync Gateway session refresh and current Nexus system inventory |

| 2962 | Preserve retail CMP MaterialAnim MAKeys during parsing |

| 2963 | Reconcile the applied overlay with the maintained series after the Discovery audio and language commits |

| 2964 | Mirror the Protocol README reconciliation into the pinned submodule overlay |

| 2965 | Port self-contained Codeberg upstream fixes for Thn, simulation data, audio and the editor |
