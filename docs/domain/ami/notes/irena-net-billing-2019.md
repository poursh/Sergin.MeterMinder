# IRENA (2019): Innovation landscape brief, net billing schemes

International Renewable Energy Agency, Abu Dhabi, 2019. ISBN 978-92-9260-133-1.
16 pages. IRENA allows free use with acknowledgement.

- Source: https://www.irena.org/-/media/Files/IRENA/Agency/Publication/2019/Feb/IRENA_Net_billing_2019.pdf,
  downloaded 2026-11-30.
- Files: `../sources/irena-net-billing-2019/` (`.pdf`, `.txt`, `.raw.txt`).

## Why it is useful

It is a neutral, citable explanation of the three ways to pay prosumers, and of
what each one asks of the metering. It is not a regulation: use it for concepts,
and use each market's rules for numbers.

## The three schemes, as the brief defines them

| Scheme | How it works | Metering |
|---|---|---|
| **Net energy metering (NEM)** | Consumption is offset by injection, and the customer pays for the net. The injected energy is in effect valued at the retail tariff. | A bidirectional ("net") meter |
| **Feed-in tariff (FiT)** | Generation and consumption are separate. Consumption pays the retail tariff, and injection earns a regulated tariff, which can be above retail. | Two separate meters |
| **Net billing** | Injection is valued at its market value, which can vary by time or place, and is subtracted **in money** from the bill for withdrawn energy. | Two meters, or **one meter with two registers** (injection and withdrawal) |

Ways to value the injected energy under net billing (the brief's Table 1):

| Method | Description | Examples |
|---|---|---|
| Static time-of-use | Rates set in advance from historical system balance | Mexico, Finland |
| Dynamic time-of-use | Rates set in real time or linked to wholesale prices | New York |
| Location-varying | Rates by network node, for congestion | Mexico, Arizona |
| Avoided cost | The marginal procurement cost the injection avoids | — |

Variants: virtual net billing (generation and consumption at different sites) and
sharing credits within multi-apartment buildings.

## The brief's case against NEM

- It values injection at retail price whatever the time of injection.
- It lets prosumers use the grid as free storage.
- It does not recover network costs.
- It can start a utility "death spiral": revenue losses lead to higher tariffs,
  which lead to more self-consumption.

## What it says about AMI

- Net billing needs **separate measurement of injection and withdrawal**, because
  the two are valued at different rates.
- Dynamic or time-of-use valuation needs **interval data** and two-way
  communication of prices.
- Location-varying tariffs need network monitoring at the node level.
- AMI (smart meters and smart inverters) is in the brief's implementation
  checklist.

## Consequences for the HES

1. Never store only a net register. Always collect import and export
   (1.8.x / 2.8.x) and the interval channels (1.29 / 2.29). Net metering, net
   billing and FiT can all be computed from these, but not the other way round.
2. The netting interval and the valuation (retail, time-of-use, dynamic, avoided
   cost) belong to the billing side (MDMS or CIS), not to the meter or the HES.
   The HES must deliver interval data that is complete, validated and
   time-aligned.
3. Under a FiT with a separate generation meter, the HES must link the two meters
   to one site.
