# Third-party components / Сторонние компоненты

The MIT license in [LICENSE](LICENSE) is for original Skydive Local code and documentation only. Third-party components, models and assets retain their respective licenses and attribution requirements. Это перечень для подготовки публикации, а не утверждение о полной юридической проверке или о праве на распространение любых бинарных пакетов.

## Source assets

- [Skydive/Assets/IntentCredits.txt](Skydive/Assets/IntentCredits.txt): adapted ruBERT-tiny2, MIT; pinned upstream model card: [cointegrated/rubert-tiny2](https://huggingface.co/cointegrated/rubert-tiny2/tree/e8ed3b0c8bbf4fb6984c3de043bf7d2f4e5969ae).
- [Skydive/Assets/ArtCredits.txt](Skydive/Assets/ArtCredits.txt): Mona Lisa catalogue reproduction, public domain (PD-Art) as credited.
- Original Skydive art is subject to provenance verification. Third-party logos appearing incidentally in application screenshots identify their respective products.

## Dependencies in the proposed public 3.5.10 rebuild

| Component | Source and terms to verify against the exact artifact |
| --- | --- |
| .NET runtime, Windows Desktop and Microsoft packages | [dotnet/runtime](https://github.com/dotnet/runtime), exact NuGet package LICENSE and THIRD-PARTY-NOTICES files |
| ONNX Runtime managed 1.22.1 / native 1.28.2 | [Microsoft ONNX Runtime](https://github.com/microsoft/onnxruntime), package license and third-party notices |
| Microsoft Edge WebView2 1.0.4402.50 | [Distribution documentation](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/distribution), applicable package license and notice |
| NAudio 2.2.1 Core/Wasapi | [NAudio](https://github.com/naudio/NAudio), MIT |
| sherpa-onnx 2.0.4 | [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx), Apache-2.0 metadata; native binary component licenses must be checked separately |
| GigaAM v3 model | [GigaAM](https://github.com/salute-developers/GigaAM), upstream MIT; hashes of the exported model and tokens verified |
| Silero VAD | [Silero VAD](https://github.com/snakers4/silero-vad), upstream MIT; v5 ONNX file hash verified |
| WeSpeaker VoxCeleb ResNet34_LM weights | [Pretrained models](https://github.com/wenet-e2e/wespeaker/blob/master/docs/pretrained.md), CC BY 4.0 for the relevant weights; exact Sherpa export hash verified; renamed by Sky, no further model modification |
| WebView2 bootstrapper, Inno Setup / WiX | Applicable redistribution terms for the exact tool or redistributable used |

The public 3.5.10 build is separate from the previous private build which used sherpa-onnx 1.13.8. The public release uses sherpa-onnx 2.0.4; upstream [merged PR #4055](https://github.com/k2-fsa/sherpa-onnx/pull/4055) removed built-in eSpeak and Piper phonemization. The native DLL extracted directly from the final MSI matches the official NuGet Windows x64 package (SHA-256 ed3560d8abd22766f97c873c00e51701fa92be2a2b9a20646e21a8cde681fb6a); old eSpeak initialization/data markers were absent. Both installers were packaged from the same verified source snapshot and publish folder, and GitHub asset hashes match its manifest. This is a technical inventory, not a legal warranty. See Skydive/ThirdPartyLicenses/MODELS.md for exact model sources and bundled license files. The public source repository is subject to its own release audit.
