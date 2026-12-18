"use strict";

const el = selector => document.querySelector(selector);
const code = el("#code");
const error = el("#error");
const retry = el("#retry");
const connection = el("#connection");
const orderId = new URLSearchParams(location.search).get("orderId")?.trim().toLowerCase();
const states = ["Pending", "Preparing", "Ready", "Cancelled"];
const labels = ["Đang chờ xử lý", "Bếp đang chuẩn bị", "Đơn đã sẵn sàng", "Đơn đã hủy"];
let current = -1;

function valid(value) {
  if (/^[a-f0-9]{8}(-[a-f0-9]{4}){3}-[a-f0-9]{12}$/i.test(value) && /[1-9a-f]/i.test(value)) return true;
  error.textContent = "Mã đơn không hợp lệ. Hãy kiểm tra và nhập lại mã gồm 36 ký tự.";
  code.setAttribute("aria-invalid", "true");
  code.focus();
  return false;
}

el("form").onsubmit = event => {
  code.value = code.value.trim();
  if (!valid(code.value)) event.preventDefault();
};
code.oninput = () => {
  error.textContent = "";
  code.removeAttribute("aria-invalid");
};
retry.onclick = () => location.reload();

function render(order) {
  const next = states.indexOf(order.status);
  if (next < 0 || order.id !== orderId) throw new Error("Invalid snapshot");
  if (next < current || current >= 2) return;
  current = next;
  el("#state").textContent = labels[next];
  el("ol").hidden = order.status === "Cancelled";
  el("ol").querySelectorAll("li").forEach((item, index) => {
    item.classList.toggle("done", index <= next);
    item.setAttribute("aria-current", index === next ? "step" : "false");
  });
  el("#customer").textContent = order.customer.name;
  el("#id").textContent = order.id;
  el("ul").replaceChildren(...order.items.map(item => {
    const row = document.createElement("li");
    row.textContent = item.name;
    const count = document.createElement("strong");
    count.textContent = "× " + item.quantity;
    row.append(count);
    return row;
  }));
  el("#total").textContent = order.items.reduce((sum, item) => sum + item.quantity, 0);
  el("article").hidden = false;
}

async function track() {
  el("#lookup").hidden = false;
  if (orderId === undefined) return;
  code.value = orderId;
  if (!valid(orderId)) return;
  el("#lookup").hidden = true;
  el("#tracking").hidden = connection.hidden = false;
  connection.textContent = "Đang kết nối";
  const config = await fetch("/config", { signal: AbortSignal.timeout(8000) }).then(r => r.json());
  const url = new URL("/orders/" + orderId, config.orderApiUrl);
  const hub = new signalR.HubConnectionBuilder().withUrl("/hubs/orders").withAutomaticReconnect().build();
  let active = true, reading = false, pending = false, timer;

  async function refresh() {
    pending = true;
    if (reading) return;
    reading = true;
    while (pending && active) {
      pending = false;
      clearTimeout(timer);
      try {
        const response = await fetch(url, { cache: "no-store", signal: AbortSignal.timeout(8000) });
        if (response.status === 404) {
          active = false;
          connection.hidden = true;
          el("#state").textContent = "Không tìm thấy đơn";
          error.textContent = "Hãy kiểm tra mã đơn và tra cứu lại.";
          await hub.stop();
          break;
        }
        if (!response.ok) throw new Error("Order API unavailable");
        render(await response.json());
        error.textContent = "";
      } catch {
        if (current < 0) el("#state").textContent = "Chưa tải được đơn";
        error.textContent = "Không thể cập nhật đơn hàng. Sẽ thử lại sau 5 giây.";
        timer = setTimeout(refresh, 5000);
      }
    }
    reading = false;
  }

  function disconnected() {
    if (!active) return;
    connection.className = "";
    connection.textContent = "Mất kết nối";
    retry.hidden = false;
  }

  async function join() {
    try {
      await hub.invoke("WatchOrder", orderId);
      connection.textContent = "Đã kết nối";
      connection.className = "online";
      retry.hidden = true;
    } catch {
      disconnected();
    }
    await refresh();
  }

  hub.on("OrderStatusChanged", change => {
    if (change.orderId === orderId) refresh();
  });
  hub.onreconnecting(() => {
    connection.className = "";
    connection.textContent = "Đang kết nối lại";
  });
  hub.onreconnected(join);
  hub.onclose(disconnected);
  window.addEventListener("pagehide", () => hub.stop());
  window.addEventListener("pageshow", event => { if (event.persisted) location.reload(); });
  try {
    await hub.start();
    await join();
  } catch {
    disconnected();
    await refresh();
  }
}

track().catch(() => {
  connection.hidden = true;
  el("#state").textContent = "Không thể kết nối";
  retry.hidden = false;
});
