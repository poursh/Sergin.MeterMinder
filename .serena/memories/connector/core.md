# Connector

Schema `cn`, `src/Modules/Connector/`. Full guide: its `CLAUDE.md` (long; search it by heading). Running listener and simulator: `src/Hosts/Sergin.MeterMinder.Hosts.Connector/README.md`.

- Composed by two hosts: `Hosts.All` (pages, event consumers, migrations) and `Hosts.Connector` (listeners).
- Aggregates are unscoped: `ConnectionProfile`, `DeviceModelProfile` (one per DM model), `DeviceProfile` (one per meter), `FirmwareObjectList` (hard-deleted).
- DM data here (device text, model, expected firmware, gateway) is a copy fed by integration events; it can lag. Settings resolve from device, firmware override, model, then the default profile.
- `DeviceProfile` status and pending reason are stored, computed by one C# rule. Do not recompute them in SQL.
- Any change of gateway clears the meter's gateway address. The Connector owns that address; DM owns the link.
- Manufacturer or standard specifics go in `Integrations/Sergin.MeterMinder.Connector.Integrations.<Name>`, never in shared Connector code, help texts included. Integrations never reference each other; only the composition root, a host or a test references one (`ConnectorIntegrationsTests`).
- Panels on DM's device and model pages are contributed from here (`ConnectorPanels`).
