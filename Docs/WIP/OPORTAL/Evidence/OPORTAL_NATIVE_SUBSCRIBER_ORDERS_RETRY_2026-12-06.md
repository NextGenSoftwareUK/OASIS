# Native subscriber Retry orders control

6 December 2026, Mike (GPT). The shipping Orders view renders Retry orders when the native orders request fails. The [accepted native CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46459343666) interrupted the original browser request and activated the exact retry by keyboard. The retry rendered the real isolated WEB4 invoice and restored focus to Orders. The normal Close and all five cleanup checks passed. The current shipping Retry orders handler matches the accepted portal source.

The public labels are View invoice and Invoice PDF. The isolated PDF browser previously verified attachment bytes through the owned fixture. Native Stripe-hosted invoice and document delivery stay open. [Isolated PDF browser CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46455179188)
