# Cinematic lighting V5

The effect is client-side and off on a clean install. Use Options → Graphics, or change
`cmu.lighting.cinematic_quality` in the client console. Saving a different preset recreates
the viewport resources. People who used the experimental V4 values should reselect their preset.

| Value | Preset | Extra lighting | Source limit | Beams |
| --- | --- | --- | ---: | ---: |
| 0 | Off | Original renderer | 0 | 0 |
| 1 | Low | Emissive layers and bloom | 16 | 0 |
| 2 | Medium | Low plus local light | 24 | 0 |
| 3 | High | Medium plus surface response, contacts and air scattering | 40 | 6 |
| 4 | Ultra (experimental) | More samples, lights and larger occlusion budgets | 64 | 12 |

## How the image is made

- The opted-in main viewport selects visible sprites and eligible point lights. The normal
  visibility, power, parent, container and map checks remain active. Secondary views and eyes
  with lighting disabled bypass the overlay. The shaders use the viewport FOV map.
- The live RSI layer and its authored crop locate the glowing element. The native point light,
  including any offset, still determines the occlusion polygon. The floor highlight is projected
  down the screen from the luminous element. A nearby door can clip the highlight without
  steering it. This is a screen-space approximation of emitter reflections. It does not trace
  scene geometry or duplicate actor sprites.
- Materials are inherited from tile definitions. Missing material data gives zero specular
  response. Current puddle and floor-water sprite alpha limit the wet mask. Water's native
  submersion shader samples the same response. The late pass runs below carpets and actors.
- Asphalt uses the colony rain intensity and the weather system's tile exposure, including
  shelter. Beams use the real light mask, local atmosphere, outdoor haze and nearby visible
  smoke. Only one nearby cloud per source contributes. Neutral fixtures in selected medical,
  industrial and crew areas get a palette accent. Saturated alarm colours are retained.
- Existing client light systems drive flickering fixtures, alert rotation and explosion
  lifetimes. Projected point lights already present on the receiving Z level add diffuse
  light. The renderer never scans another level. Reduced motion and disabled flashing suppress
  additional combat and beacon flashes.
- Occlusion meshes reuse exact local edge sets when the viewport geometry changes elsewhere.
  Over-budget geometry fails closed. A quarter of the selected slots can go to transients.
  With `cmu.lighting.cinematic_adaptive`, sustained slow, busy frames halve the source cap and
  skip scattering. Recovery takes two stable or quiet seconds. The preset and targets stay put.

## Reproduce the review

Start a local client and server. The server command requires Mapping permissions and a test
session. Use a disposable server. The reference map is a separately loaded, powered copy,
and the review command moves the named player.

```text
cmu_cinematic_demo <player> reference
cmu_cinematic_demo <player> capture 3
cmu_cinematic_demo <player> resume
cmu_cinematic_demo <player> materials
cmu_cinematic_demo <player> water
cmu_cinematic_demo <player> industrial-static
```

Wait for the player to arrive before starting a capture. The capture pauses the review map
and holds the player still. After the client reports completion, use `resume` to release the
review freeze or switch to another review scene. The material scene has matte metal, polished
metal, sterile tile and wet metal from left to right. The water scene adds shallow water and
a submerged marine. Use `state lamp-off`, `state screens-off`, `state alarm`, `state spotlight`
and `state all` on the industrial set to isolate changes.

The client writes unmodified world viewport PNGs and `frame-times.log` under
`cinematic-lighting/<UTC>` in its user data directory. Each preset has a two-second warm-up.
Timing finishes before readbacks. Compare frames only at the same zoom, camera, resolution
and power state. Run `cmu_cinematic_stats` for CPU submission time, source count, mesh
rebuilds and render-target memory. Frame intervals include the whole client. Isolated GPU
cost requires a graphics profiler.

Use `cmu_cinematic_debug reflections`, `materials`, `occlusion` or `emissive` on High to
inspect the fields. Return with `cmu_cinematic_debug all`. Check window resize, Off → High
→ Medium → Off, power loss, moving doors, night vision, hidden equipment, lower decks,
weather transitions and dense fire before promoting a preset to a server recommendation.
