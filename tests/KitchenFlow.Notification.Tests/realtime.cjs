// Launched by scripts/Test-Week4.ps1 in a disposable Docker project.
const { chromium } = require("../../.local/week4/node_modules/playwright-core");
const assert = require("node:assert/strict");
const { execFileSync } = require("node:child_process");
const { randomUUID } = require("node:crypto");
const { mkdirSync } = require("node:fs");
const { setTimeout: sleep } = require("node:timers/promises");
const env = process.env;
assert.match(env.COMPOSE_PROJECT_NAME, /^kfw4test-[a-f0-9]{8}$/);
const web = env.TRACKING_ORIGIN;
const api = env.PUBLIC_ORDER_API_URL;
const management = "http://localhost:" + env.RABBITMQ_MANAGEMENT_PORT + "/api";
const auth = "Basic " + Buffer.from("kitchenflow:" + env.RABBITMQ_PASSWORD).toString("base64");
const screens = ".local/week4/screenshots";
mkdirSync(screens, { recursive: true });

function compose(...args) {
  return execFileSync("docker", ["compose", "--profile", "apps", "--profile", "client", ...args],
    { encoding: "utf8", timeout: 120000 }).trim();
}

async function until(check, message) {
  for (let n = 0; n < 120; n++) {
    if (await check()) return;
    await sleep(500);
  }
  throw Error(message);
}

async function request(url, body) {
  const response = await fetch(url, {
    method: body === undefined ? "GET" : "POST",
    headers: { "Content-Type": "application/json", ...(url.startsWith(management) && { Authorization: auth }) },
    body: JSON.stringify(body), signal: AbortSignal.timeout(8000)
  });
  assert.ok(response.ok, url + " " + response.status);
  if (response.status !== 204) return response.json();
}

const create = () => request(api + "/orders", { customerId: 1,
  items: [{ menuItemId: 1, quantity: 2 }, { menuItemId: 2, quantity: 1 }] });
const queue = (suffix = "") => request(management + "/queues/%2F/kitchen.notifications.order-status" + suffix);
async function publish(payload) {
  const response = await request(management + "/exchanges/%2F/kitchen.events/publish", {
    properties: { delivery_mode: 2, content_type: "application/json" },
    routing_key: "order.status.changed.v1", payload, payload_encoding: "string"
  });
  assert.ok(response.routed);
}

async function test(browser) {
  const page = await browser.newPage({ viewport: { width: 1280, height: 880 } });
  const errors = [];
  page.on("pageerror", e => errors.push(e.message));
  page.setDefaultTimeout(60000);
  const see = text => page.getByText(text, { exact: true }).first().waitFor();
  const capture = async name => {
    await page.evaluate(() => document.fonts.ready);
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
    await page.screenshot({ path: screens + "/" + name + ".png", fullPage: true });
  };
  await until(async () => {
    try { return (await request(web + "/health")).status === "ok" && (await request(api + "/menu")).length; }
    catch { return false; }
  }, "Startup failed");
  await until(async () => (await queue()).consumers === 1, "Missing subscription");
  console.log("PASS TC01 TC07 startup and single consumer");
  await page.goto(web);
  await capture("lookup");
  await page.fill("input", "bad");
  await page.press("input", "Enter");
  await page.waitForSelector("input[aria-invalid=true]");
  await page.goto(web + "/track?orderId=" + randomUUID());
  await see("Không tìm thấy đơn");
  await page.goto(web);
  console.log("PASS TC23 invalid input and missing order");

  compose("stop", "kitchen-worker");
  const a = await create(), b = await create();
  assert.equal(a.status, "Pending");
  const watch = async (client, method, id) => page.evaluate(
    ([client, method, id]) => window.clients[client].invoke(method, id), [client, method, id]);
  await page.evaluate(async () => {
    window.events = [[], [], []];
    window.clients = events.map((list) => {
      const hub = new signalR.HubConnectionBuilder().withUrl("/hubs/orders").build();
      hub.on("OrderStatusChanged", e => list.push(e));
      return hub;
    });
    await Promise.all(clients.map(c => c.start()));
  });
  const events = () => page.evaluate(() => window.events);
  for (const i of [0, 1, 2]) await watch(i, "WatchOrder", a.id);
  await watch(2, "WatchOrder", b.id);
  await request(api + "/orders/" + a.id + "/cancel", {});
  await until(async () => (await events()).every((list, i) => i === 2 || list.length), "Cancellation missing");
  const cancelled = (await events())[0][0];
  assert.equal(cancelled.status, "Cancelled");
  assert.equal(cancelled.orderId, a.id);
  await watch(0, "UnwatchOrder", a.id);
  await publish(JSON.stringify(cancelled));
  await publish("{");
  await publish(JSON.stringify({ ...cancelled, eventId: randomUUID() }));
  await until(async () => (await queue(".dead")).messages_ready >= 1, "Missing quarantine");
  await until(async () => (await events())[1].length >= 2, "Missing control event");
  assert.deepEqual((await events()).map(list => list.length), [1, 2, 0]);
  assert.ok(compose("logs", "notification-api").includes("Skipped duplicate event " + cancelled.eventId));
  console.log("PASS TC02 TC03 TC04 TC05 TC06 TC10 TC11 TC12 groups, cancel, duplicate and quarantine");
  const link = id => web + "/track?orderId=" + id;
  await page.goto(link(a.id));
  await see("Đơn đã hủy");
  await capture("cancelled");
  await page.locator(".back").click();
  await page.fill("input", b.id);
  await page.press("input", "Enter");
  await see("Đang chờ xử lý");
  assert.equal(await page.textContent("#total"), "3");
  await capture("pending");
  console.log("PASS TC14 pending with worker stopped", b.id);
  compose("start", "kitchen-worker");
  await see("Bếp đang chuẩn bị");
  await capture("preparing");
  await see("Đơn đã sẵn sàng");
  await page.setViewportSize({ width: 375, height: 760 });
  await capture("ready-mobile");
  console.log("PASS TC08 TC09 TC15 TC24 live Preparing then Ready");
  const read = page.waitForResponse(r => r.url() === api + "/orders/" + b.id);
  await publish(JSON.stringify({ ...cancelled, orderId: b.id, status: "Preparing", eventId: randomUUID() }));
  await read;
  await see("Đơn đã sẵn sàng");
  await page.reload();
  await see("Đơn đã sẵn sàng");
  console.log("PASS TC13 TC22 delayed Preparing, late join after Ready");

  compose("stop", "kitchen-worker");
  const c = await create();
  await page.goto(link(c.id));
  await see("Đang chờ xử lý");
  compose("stop", "notification-api");
  await see("Đang kết nối lại");
  await capture("reconnecting");
  await request(api + "/orders/" + c.id + "/cancel", {});
  await until(async () => (await queue()).messages_ready > 0, "No backlog");
  console.log("PASS TC16 TC20 durable backlog and reconnecting");
  const joined = page.waitForResponse(r => r.url() === api + "/orders/" + c.id);
  compose("start", "notification-api");
  await see("Đã kết nối");
  await joined;
  await see("Đơn đã hủy");
  await until(async () => (await queue()).messages === 0, "Backlog remained");
  assert.ok(compose("logs", "notification-api").split("watching " + c.id).length >= 3);
  console.log("PASS TC17 TC21 backlog drained, rejoined and refreshed", c.id);

  compose("stop", "rabbitmq");
  const d = await create();
  const unsent = () => compose("exec", "-T", "postgres", "psql", "-U", "kitchenflow", "-Atc",
    `SELECT count(*) FROM "OutboxMessages" WHERE "OrderId"='${d.id}' AND "SentAtUtc" IS NULL`);
  assert.equal(unsent(), "1");
  compose("up", "-d", "--wait", "rabbitmq");
  compose("start", "kitchen-worker");
  await until(async () => (await request(api + "/orders/" + d.id)).status === "Ready", "Recovery failed");
  await until(() => unsent() === "0", "Outbox still pending");
  await until(async () => (await queue()).consumers === 1, "Consumer did not recover");
  console.log("PASS TC18 TC19 outbox recovery", d.id);

  const result = compose("run", "--rm", "realtime-client");
  console.log(result);
  assert.match(result, /POST .*Pending/);
  assert.match(result, /WatchOrder /);
  assert.match(result, /OrderStatusChanged .* Ready/);
  assert.match(result, /GET .* Ready/);
  assert.deepEqual(errors, []);
  console.log("PASS TC25 TC26 console and Compose");
}

(async () => {
  const browser = await chromium.launch({ channel: process.env.CHROME_CHANNEL || "chrome" });
  try { await test(browser); }
  finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
