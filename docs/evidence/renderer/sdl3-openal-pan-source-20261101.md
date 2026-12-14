# Stereo pan source comparison (2026-11-01)

The rebuilt loopback probe identifies OpenAL Soft 1.23.1 for both contexts.
The version-specific upstream [renderer setup](https://github.com/kcat/openal-soft/blob/1.23.1/alc/panning.cpp)
selects Pairwise mode for ordinary stereo and supplies a stereo Ambisonic decoder.
The [mono-source path](https://github.com/kcat/openal-soft/blob/1.23.1/alc/alu.cpp)
uses `ScaleAzimuthFront` with scale 1.5 before calculating direction coefficients
and channel gains. HRTF follows a separate path.

The Client helper `AudioManager.CalculateSpatialPanGains` instead projects the
source direction onto the listener right vector and applies square-root
equal-power gains. These are different spatialization algorithms. A channel
ratio difference is therefore expected; it does not alone establish a broken
coordinate system. The exact decoder gains and measured curve still need to be
reconciled before selecting a replacement SDL3 algorithm. No upstream source
was copied into the Client.

This source audit is specific to the loaded 1.23.1 implementation. It does not
establish physical speaker/headphone parity, rear/elevated source behavior,
or moving-listener acceptance. The existing HRTF-preserving automatic backend
selection remains necessary.
