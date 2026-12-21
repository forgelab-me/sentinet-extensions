# DynamicMock

A Sentinet message pipeline component that answers requests itself, from a JSON file, instead of calling a backend. The answers depend on the request: its path, its query string, its method, its body and the time. Nothing is remembered between two calls.

It is for testing and demos: a client can be developed, tested or shown against an API that does not exist (yet, or anymore), or that must not be reached.

## Contents

- [Installation](#installation)
- [The definition file](#the-definition-file)
- [What it does not do](#what-it-does-not-do)

## Installation

1. Copy `DynamicMock.dll` into the `extensions` folder of the Sentinet Node, and put your definition file where the node can read it.
2. In the Administrative Console, open **Repository → Configuration → Extensibility** and add a **Custom Pipeline Component**:
   - **Assembly**: `DynamicMock`
   - **Type**: `DynamicMock.DynamicMockComponent`
   - **Allowed Positions**: *Inbound Request* only. The component ends the request with its own response, so it cannot sit anywhere else.
3. On the virtual service version, open **Processing → Pipeline** and drag the component from the **Custom** group into the Request-Inbound pipeline.
4. Its configuration is the path of the definition file, absolute or relative to the node folder. The file is read when the node imports the component's configuration, and a wrong path or a file that is not a valid definition stops it with an error there rather than at the first request. How Sentinet reports that error has not been checked.

The beginning of the request path is ignored when routes are matched, so the base path of the virtual service does not matter: `/mock/api/v1/hosts` matches the route `/api/v1/hosts`.

## The definition file

```json
{
  "notFound": { "error": "no such thing" },
  "time": { "reference": "2026-12-20T12:00:00Z", "nanos": ["time_nano"] },
  "data": { "containers": [ { "id": "c1", "host_id": "a", "state": "running" } ] },
  "routes": [ ... ]
}
```

| Key | Meaning |
|---|---|
| `notFound` | The body of the 404 for a request no route matches. Default: `{"error":"no mock for GET /path"}`. |
| `time` | Keeps the dates of `data` young. See below. Leave it out and dates are served as written. |
| `data` | Named collections: arrays of JSON objects. |
| `routes` | The routes, tried in order. The first that matches answers. |

### Routes

A route has a `path` (`{name}` captures one segment), an optional `method` (default `GET`), an optional `status` (default `200`), and one of three ways to answer.

**A fixed body**: `"body": { ... }`. Without a `body` the answer is empty, which is what a 204 needs.

**One item of a collection**: `"item": "containers", "by": "id"` serves the element whose `id` equals the `{id}` of the path, or a 404.
- `"omit": ["id"]` removes fields from the answer, for fields that were only there to find the item.
- `"tail": { "param": "tail", "field": "lines", "values": ["100", "all"], "default": "100" }` keeps the last N entries of an array, N coming from `?tail=`. The answer says which N it kept, in a `tail` field. A value that is not in `values` becomes `default`.
- `"notFound": { ... }` is the 404 body for this route only.

**A list**: `"list": "containers", "wrap": "containers"` serves the whole collection as `{ "containers": [ ... ] }`.
- `"filters": { "host": "host_id" }`: `?host=a` keeps the items whose `host_id` is `a`. An empty or missing parameter filters nothing.
- `"page": { "before": "time_nano", "limit": 100, "max": 200 }`: the collection is ordered newest first; `?before=N` keeps the items whose `time_nano` is below `N`; `?limit=` sets the size (default `limit`, never above `max`).

**Only for a matching body**: `"when": { "username": "demo", "password": "x" }` makes a route apply only if the JSON body of the request has these values. Put the refusing route right after it, without `when`:

```json
{ "method": "POST", "path": "/login", "status": 201, "when": { "password": "x" }, "body": { "token": "..." } },
{ "method": "POST", "path": "/login", "status": 401, "body": { "error": "invalid credentials" } }
```

### Dates

With `time`, the data is written once, at the `reference` instant, and every answer moves its dates to the present: a text that starts with a date (`2026-12-20T06:40:00Z ...`, or Docker's `2026-12-14 14:00:00 +0000 UTC`) and the numbers named in `nanos` (a date in nanoseconds). An age that was "five hours" stays five hours.

The move is a whole number of minutes, so two requests a few seconds apart see the same dates, and paging with `before` keeps working on dates that were already moved. Paging across a change of minute can skip or repeat an item that sits at the very edge. Dates are UTC, to 100 nanoseconds.

## What it does not do

- **It remembers nothing.** A `POST .../restart` answers 204 and the next `GET` is unchanged.
- **It validates nothing but `when`.** A malformed `?limit=` is a default, not a 400.
- **Matching is by equality of strings.** No patterns, no ranges, no XML or SOAP.
- **It has not been tested inside a running Sentinet Node.** The engine is covered by unit tests; the component that connects it to the pipeline is a few lines modelled on Nevatech's samples. Try it on a virtual service before relying on it.
