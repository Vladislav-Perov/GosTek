import { test } from "node:test";
import assert from "node:assert/strict";
import worker from "./worker.js";

const env = { GROQ_API_KEY: "test-key", GENERATION_LIMIT: { limit: async () => ({ success: true }) } };

test("timeouts report the failing provider, never the prompt, and stop after two attempts", async t => {
  const logs = [];
  t.mock.method(console, "warn", line => logs.push(JSON.parse(line)));
  const deadlines = [];
  t.mock.method(AbortSignal, "timeout", ms => {
    deadlines.push(ms);
    const controller = new AbortController();
    queueMicrotask(() => controller.abort());
    return controller.signal;
  });
  t.mock.method(globalThis, "fetch", async (_url, { signal }) => {
    await Promise.resolve();
    signal.throwIfAborted();
  });
  let units = 0;
  const bindings = { ...env, GENERATION_LIMIT: { limit: async () => ({ success: ++units <= 2 }) },
    AI: { run: () => new Promise(() => {}) } };
  const response = await worker.fetch(request({ kind: "document_text", message: "private example" }), bindings);
  assert.equal(response.status, 504);
  assert.deepEqual(deadlines, [6000, 10000]);
  assert.equal(units, 2);
  assert.deepEqual(logs.map(x => x.provider), ["groq", "workers_ai"]);
  assert.equal(logs[0].requestId, logs[1].requestId);
  assert.ok(logs.every(x => x.category === "timeout" && x.elapsedMs >= 0));
  assert.doesNotMatch(JSON.stringify(logs), /private example|test-key/);
});

for (const allowed of [1, 2]) {
  test("connection loss respects provider attempt budget " + allowed, async t => {
    let attempts = 0, backups = 0;
    const upstream = t.mock.method(globalThis, "fetch", async () => { throw new TypeError("offline"); });
    const bindings = {
      ...env,
      GENERATION_LIMIT: { limit: async () => ({ success: ++attempts <= allowed }) },
      AI: { run: async () => {
        backups++;
        return { response: { text: "Я опоздал из-за автобуса.", question: "" } };
      } },
    };
    const response = await worker.fetch(request({ kind: "explanation", message: "Опоздал из-за автобуса" }), bindings);
    assert.equal(upstream.mock.callCount(), 1);
    assert.equal(attempts, 2);
    assert.equal(backups, allowed - 1);
    assert.equal(response.status, allowed === 1 ? 429 : 200);
    if (allowed === 1) assert.equal(response.headers.get("Retry-After"), "60");
  });
}

test("writing task reaches the provider with Belarusian and comment instructions", async t => {
  const message = "Умовы сустрэчы.\n\nЗадача Гостіка. Правер лагічныя супярэчнасці.";
  let messages;
  mockProvider(t, { text: "Яўных супярэчнасцей няма.", question: null }, data => { messages = data.messages; });
  const response = await worker.fetch(request({ kind: "document_text", message }), env);
  assert.equal(response.status, 200);
  assert.match(messages[0].content, /па-беларуску/);
  assert.match(messages[0].content, /только комментарий/);
  assert.equal(JSON.parse(messages[1].content).message, message);
});

for (const kind of ["explanation", "document_text"]) {
  test("both providers get the same task and factual constraints for " + kind, async t => {
    let primaryMessages;
    mockProvider(t, { text: "Сегодня я опоздал.", question: null }, data => {
      primaryMessages = data.messages;
    });
    const backup = { ...env, AI: { run: async (_model, options) => {
      assert.deepEqual(options.messages.slice(0, 2), primaryMessages);
      return { response: { text: "Я опоздал из-за автобуса.", question: "" } };
    } } };
    const response = await worker.fetch(request({ kind, message: "Опоздал из-за автобуса" }), backup);
    assert.equal(response.status, 200);
    assert.match(primaryMessages[0].content, kind === "explanation" ? /от первого лица/ : /для заявления/i);
    assert.deepEqual(await response.json(), { text: "Я опоздал из-за автобуса.", question: null });
  });
}

for (const result of [
  { text: "Опоздал на 25 минут.", question: null },
  { text: "Я, [ФИО_1], работаю в компании.", question: null },
  { text: "Уважаемый [EMAIL_1], прошу перенести встречу.", question: null },
  { text: null, question: "Что произошло? Где вы работаете?" },
  { text: null, question: "Какие у вас ФИО?" },
  { text: null, question: "Вы опоздали на 40 минут?" },
  { text: "Я опоздал 15 марта.", question: null },
]) {
  test("both providers reject " + (result.text ?? result.question), async t => {
    mockProvider(t, result);
    const backupOnly = { GENERATION_LIMIT: env.GENERATION_LIMIT, AI: { run: async () => ({ response: result }) } };
    for (const provider of [env, backupOnly]) {
      const response = await worker.fetch(request({
        message: "Опоздал на 15 минут. Контакт [EMAIL_1].", kind: "explanation",
      }), provider);
      assert.equal(response.status, 502);
    }
  });
}

function request(body) {
  return new Request("https://example.com/generate", { method: "POST", body: JSON.stringify(body) });
}

function mockProvider(t, result, check = () => {}) {
  return t.mock.method(globalThis, "fetch", async (_url, options) => {
    check(JSON.parse(options.body));
    return Response.json({ choices: [{ message: { content: JSON.stringify(result) } }] });
  });
}

test("returns only the generated fragment and sends only the chat revision", async t => {
  const user = { message: "Shorten it", previousText: "A longer fragment." };
  mockProvider(t, { text: "A short fragment.", question: null }, providerRequest => {
    assert.deepEqual(JSON.parse(providerRequest.messages[1].content), user);
    assert.equal(providerRequest.response_format.json_schema.strict, true);
  });
  const response = await worker.fetch(request({ ...user, kind: "document_text" }), env);
  assert.equal(response.status, 200);
  assert.deepEqual(await response.json(), { text: "A short fragment.", question: null });
});

test("returns a clarification separately from a fragment", async t => {
  mockProvider(t, { text: null, question: "What happened?" });
  const response = await worker.fetch(request({ message: "Write an explanation", kind: "explanation" }), env);
  assert.equal(response.status, 200);
  assert.deepEqual(await response.json(), { text: null, question: "What happened?" });
});

test("rejects document fields and profile data at the API boundary", async t => {
  const upstream = mockProvider(t, {});
  const response = await worker.fetch(request({
    message: "Draft an explanation", kind: "explanation", fields: { name: "private" },
  }), env);
  assert.equal(response.status, 400);
  assert.equal(upstream.mock.callCount(), 0);
});

test("rejects a result containing both a question and a fragment", async t => {
  mockProvider(t, { text: "Draft", question: "Question?" });
  const response = await worker.fetch(request({ message: "Draft an explanation", kind: "explanation" }), env);
  assert.equal(response.status, 502);
});

test("rejects an oversized body without Content-Length", async () => {
  const response = await worker.fetch(request({ message: "a".repeat(65 * 1024), kind: "explanation" }), env);
  assert.equal(response.status, 413);
});

test("reports unconfigured, rate-limited and unavailable providers", async t => {
  const body = { message: "Draft an explanation", kind: "explanation" };
  assert.equal((await worker.fetch(request(body), {})).status, 503);
  const limited = { ...env, GENERATION_LIMIT: { limit: async () => ({ success: false }) } };
  assert.equal((await worker.fetch(request(body), limited)).status, 429);
  t.mock.method(globalThis, "fetch", async () => new Response(null, { status: 503 }));
  assert.equal((await worker.fetch(request(body), env)).status, 503);
});

test("uses Workers-compatible manual redirects and rejects an upstream redirect", async t => {
  const upstream = t.mock.method(globalThis, "fetch", async (_url, options) => {
    assert.equal(options.redirect, "manual");
    return Response.redirect("https://example.com/redirect", 302);
  });
  const response = await worker.fetch(request({ message: "Draft an explanation", kind: "explanation" }), env);
  assert.equal(response.status, 503);
  assert.equal(upstream.mock.callCount(), 1);
});

test("falls back to Workers AI after Groq rejects the request", async t => {
  t.mock.method(globalThis, "fetch", async () => new Response(null, { status: 403 }));
  const backup = { ...env, AI: { run: async (_model, options) => {
    assert.equal(options.response_format.type, "json_schema");
    return { response: { text: "I was late due to a bus breakdown.", question: null } };
  } } };
  const response = await worker.fetch(request({ message: "My bus broke down", kind: "explanation" }), backup);
  assert.equal(response.status, 200);
  assert.deepEqual(await response.json(), { text: "I was late due to a bus breakdown.", question: null });
});
