# Examples

Two payloads, in the JSON encoding, for one small made-up system: a
storefront web service and a media service, both calling an object store. It
does not describe any real company, product or incident.

| File | What it holds |
| --- | --- |
| [object-store-outage.json](object-store-outage.json) | The baseline half (services, calls, traffic) and the chaos half: during a window of the run, GET and PUT calls to the object store fail with HTTP 503, and GET calls slow down by 4 seconds. The `sources` link is a placeholder. |
| [object-store-baseline-only.json](object-store-baseline-only.json) | The same baseline half with no chaos: the healthy system. A reader that runs the baseline case only accepts this file and refuses the other. |

The two files differ only in the `chaos` member. Running both gives the same
system before and during the failure.

The conformance vectors in [../conformance](../conformance) use a smaller
version of the same graph.
