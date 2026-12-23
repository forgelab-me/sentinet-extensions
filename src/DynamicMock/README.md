# DynamicMock

A Sentinet message pipeline component that answers requests itself, from a JSON file, instead of calling a backend. The answers depend on the request: its path, its query string, its method, its body and the time. Nothing is remembered between two calls.

It is for testing and demos: a client can be developed, tested or shown against an API that does not exist (yet, or anymore), or that must not be reached.

## Contents

- [Installation](#installation)
- [The definition file](#the-definition-file)
- [Example: a placeholder API](#example-a-placeholder-api)
- [What it does not do](#what-it-does-not-do)

## Installation

1. Copy `DynamicMock.dll` into the `extensions` folder of the Sentinet Node, and put your definition file where the node can read it.
2. In the Administrative Console, open **Repository → Configuration → Extensibility** and add a **Custom Pipeline Component**:
   - **Assembly**: `DynamicMock`
   - **Type**: `DynamicMock.DynamicMockComponent`
   - **Allowed Positions**: *Inbound Request* only. The component ends the request with its own response, so it cannot sit anywhere else.
3. On the virtual service version, open **Processing → Pipeline** and drag the component from the **Custom** group into the Request-Inbound pipeline.
4. Its configuration is the path of the definition file, absolute or relative to the Sentinet Node folder. A path that is wrong, or a file that is not a valid definition, does not stop the component from being created: every request is answered with a `500` `{"error":"DynamicMock: no definition is loaded, see the log of the node"}`. The reason, with the full path, is in the log of the node (`docker logs` for a container) and in the trace.

The beginning of the request path is ignored when routes are matched, so the base path of the virtual service does not matter: `/mock/api/v1/hosts` matches the route `/api/v1/hosts`.

The virtual service needs an operation for each path the clients call: for a path that has none, Sentinet answers `404` "does not match any service operation" by itself, before the component runs. The definition file is read when the node loads the component, so restart the node after changing it.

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
- `"page": { "before": "time_nano", "limit": 100, "max": 200 }`: the collection is ordered newest first; `?before=N` keeps the items whose `time_nano` is below `N` (the field can also be any other number, such as an `id`; only a field named in `time.nanos` is moved with the dates); `?limit=` sets the size (default `limit`, never above `max`).

**Only for a matching body**: `"when": { "username": "demo", "password": "x" }` makes a route apply only if the JSON body of the request has these values. Put the refusing route right after it, without `when`:

```json
{ "method": "POST", "path": "/login", "status": 201, "when": { "password": "x" }, "body": { "token": "..." } },
{ "method": "POST", "path": "/login", "status": 401, "body": { "error": "invalid credentials" } }
```

### Dates

With `time`, the data is written once, at the `reference` instant, and every answer moves its dates to the present: a text that starts with a date (`2026-12-20T06:40:00Z ...`, or Docker's `2026-12-14 14:00:00 +0000 UTC`) and the numbers named in `nanos` (a date in nanoseconds). An age that was "five hours" stays five hours.

The move is a whole number of minutes, so two requests a few seconds apart see the same dates, and paging with `before` keeps working on dates that were already moved. Paging across a change of minute can skip or repeat an item that sits at the very edge. Dates are UTC, to 100 nanoseconds.

## Example: a placeholder API

[`examples/placeholder.json`](examples/placeholder.json) is an internal placeholder API in the spirit of JSONPlaceholder (users, posts, comments, todos and a job log), with dates that follow the clock. Use it to try the component, to give a client something to call before its API exists, or as the start of your own.

### Set it up

1. Copy `placeholder.json` where the node can read it, for example `extensions/mocks/placeholder.json`.
2. Create a REST virtual service, for example at `/placeholder`, with the operations of the table below.
3. Add the component to its Request-Inbound pipeline, with `extensions/mocks/placeholder.json` as configuration.

### What it answers

| Request | Answer |
|---|---|
| `GET /status` | A fixed body, started six hours ago |
| `GET /users` | The users; `?role=editor` filters them |
| `GET /users/{id}` | One user, or `404` `{"error":"no such user"}` |
| `GET /posts` | Posts, newest first, 5 by default and 20 at most; `?userId=`, `?limit=`, `?before=` |
| `GET /posts/{id}` | One post, or `404` |
| `POST /posts` | `201` `{"id":7}`; nothing is stored |
| `DELETE /posts/{id}` | `204`; nothing is removed |
| `GET /comments` | The comments; `?postId=6` for one post |
| `GET /todos` | The todos; `?userId=` and `?completed=` |
| `GET /jobs/{id}/log` | The log of the job `backup`; `?lines=2` or `10` |
| `POST /login` | `201` with a token for `alice` / `demo`, `401` otherwise |

### Try it

The answers below are those of 22 December 2026 at 15:00 UTC. On another day the dates differ, and their distance to now stays the same.

```bash
BASE=https://sentinet.example.com/placeholder
```

**Filters and dates.** This todo was written as due two days after the reference, so it is always due in two days:

```bash
curl "$BASE/todos?userId=1&completed=false"
```

```json
{ "todos": [ { "id": 2, "userId": 1, "title": "Renew the certificate", "completed": false,
               "dueAt": "2026-12-24T15:00:00Z" } ] }
```

**Paging.** The first call answers posts 6 and 5. Giving the `time_nano` of the last one as `before` answers 4 and 3:

```bash
curl "$BASE/posts?limit=2"
curl "$BASE/posts?limit=2&before=1797948000000000000"
```

**The end of a log.** The dates at the start of the lines move too:

```bash
curl "$BASE/jobs/backup/log?lines=2"
```

```json
{ "lines": [ "2026-12-22T14:44:00Z upload done", "2026-12-22T14:45:00Z backup finished" ], "tail": "2" }
```

**An answer that depends on the body.**

```bash
curl -i -H "Content-Type: application/json" -d '{"username":"alice","password":"demo"}' "$BASE/login"
```

```json
{ "token": "demo-token", "userId": 1 }
```

The sign-in is pretend: no route checks the token. The mock answers every request that reaches it, so check who can call the service before you expose it.

### Make it yours

Add a collection to `data` and its routes to `routes`, add the operations to the virtual service, and restart the node:

```json
"products": [ { "id": "p1", "name": "Widget", "stock": 4, "updatedAt": "2026-01-01T11:30:00Z" } ]
```

```json
{ "path": "/products", "list": "products", "wrap": "products", "filters": { "name": "name" } },
{ "path": "/products/{id}", "item": "products", "by": "id" }
```

Write the dates as if it were the `reference` instant: with a reference at noon, `11:30` is always "half an hour ago".

## What it does not do

- **It remembers nothing.** A `POST .../restart` answers 204 and the next `GET` is unchanged.
- **It echoes nothing.** A `POST` answers the body written in its route, not what was sent, and makes up no identifier.
- **It has no nested collections.** Paths are matched from their end, so `/users/3/posts` answers the `/posts` list, unfiltered: use `/posts?userId=3`.- **It validates nothing but `when`.** A malformed `?limit=` is a default, not a 400.
- **Matching is by equality.** Texts and numbers are compared as strings, an object or an array in a `when` must be equal in full. No patterns, no ranges, no XML or SOAP.
- **It does not work on Sentinet 7.0.2102.** On that node the response body is never sent ("Content-Length mismatch" in the node log). Nevatech has fixed this: use a newer node.
- **It has been run in a Sentinet Node only for a `GET`.** The engine is covered by unit tests, and on a Sentinet 7.0.2323 node in a Linux container the component answered a `GET` with its JSON body, which the Recording tab shows. A request with a body (`when`) and the answers without a body (204) have not been run there. The component cannot be tested outside a node: Nevatech's pipeline context needs the node's own routing state.
