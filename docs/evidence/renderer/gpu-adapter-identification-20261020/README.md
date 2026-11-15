# GPU-Zuordnung der Rendererprofile (2026-10-20)

Die lokale PCI- und Mesa-Erkennung ordnet die Geräte dieses Linux-Hosts so zu:

| Einsatz | GPU | Treiber | Mesa/OpenGL |
|---|---|---|---|
| Standard-X-Desktop (`glxinfo -B`) | Intel HD Graphics 4600, PCI `8086:0416` | `i915` | Mesa 23.2.1, OpenGL 4.6, beschleunigt |
| PRIME-Offload (`DRI_PRIME=1 glxinfo -B`) | NVIDIA Quadro K1100M / GK107GLM, PCI `10de:0ff6`, Mesa-Gerät `NVE7` | `nouveau` | Mesa 23.2.1, OpenGL 4.3, beschleunigt |

Der SDL3-Offscreen-Client meldet OpenGL 4.3 und `NVE7`. Das entspricht der
Quadro K1100M und dem offenen Nouveau-Treiber, nicht dem Standard-X-Renderer
Intel HD 4600. Ein weiterer Start mit `DRI_PRIME=0` und SDL3 `offscreen`
meldete weiterhin `NVE7`; dieser Treiberpfad ließ sich damit nicht auf die
Intel-GPU umschalten.

Damit sind die vorherigen `NVE7`-Profile der Quadro K1100M unter Nouveau
zuzuordnen. Sie messen weder die Intel-HD-4600-Ausführung des normalen
X-Desktops noch eine RTX 5060. Die genaue FPS-Wirkung im regulären sichtbaren
SDL-Fenster bleibt separat zu messen. Die Rendererprofile sind weiterhin
Diagnosewerte: Auflösung und Softwarekonfiguration sind festgehalten, die
Spielszene und Projektile bewegen sich aber während der Frames.

## Quellbefunde

- `lspci -nnk`: Intel `8086:0416` mit `i915`; NVIDIA `10de:0ff6` mit `nouveau`.
- `glxinfo -B`: Standard-Display `Mesa Intel(R) HD Graphics 4600 (HSW GT2)`.
- `DRI_PRIME=1 glxinfo -B`: Mesa-Gerät `NVE7 (0xff6)`, 2047 MiB dedizierter
  Videospeicher und `Accelerated: yes`.
- Der SDL3-Offscreen-Client protokolliert denselben Renderer `NVE7`.
