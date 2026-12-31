# DeviceManagement

Schema `dm`, `src/Modules/DeviceManagement/`. Full guide: its `CLAUDE.md`.

- `Device` is the only scoped aggregate in the platform. `Manufacturer` (children `DeviceModel`, `FirmwareVersion`) is global.
- `DeviceIntenralId` is the internal id; `DeviceId` is the business string key.
- Device stores its model, not its manufacturer.
- Before `Manufacturer.AddModel` or any firmware change, load with `GetWithModelsAsync`. `GetAsync` loads no models, so duplicate checks silently pass.
- Model and firmware commands use the manufacturer's permission and row version.
- Code says `Gateway`, UI says "Gateway/DCU". Kind belongs to the model and never changes. The link belongs to the meter (`Device.GatewayId`) and is only a record here; the DCU is told nothing.
- Never name a gateway outside the caller's reach: `GatewayId` is returned, `GatewayDeviceId` is null. Test "has a gateway" with `GatewayId`.
- The Connector consumes this module's events and copies data from it: see `mem:device-communication/core` before changing an event or a gateway link.
