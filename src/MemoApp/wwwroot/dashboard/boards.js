// Boards: notebook-style tabs with switch / create / delete (double-click the selected tab to rename). Notes are loaded by sticky-notes.js.
const boardTabs = document.getElementById("boardTabs");
const ACTIVE_BOARD_KEY = "memo.activeBoard";
const DEFAULT_BOARD_ID = "board-default";

let boards = [];

const dialog = document.getElementById("boardDialog");
const dialogForm = document.getElementById("boardDialogForm");
const dialogTitle = document.getElementById("boardDialogTitle");
const dialogText = document.getElementById("boardDialogText");
const dialogInput = document.getElementById("boardDialogInput");
const dialogOk = document.getElementById("boardDialogOk");
const dialogCancel = document.getElementById("boardDialogCancel");

// Shows the shared dialog; resolves with the input value (or true for confirm-only), or null when cancelled.
function showDialog({ title, text = "", value = null, okLabel = "OK", danger = false }) {
    dialogTitle.textContent = title;
    dialogText.textContent = text;
    dialogText.hidden = !text;
    dialogInput.hidden = value === null;
    dialogInput.value = value ?? "";
    dialogOk.textContent = okLabel;
    dialogOk.classList.toggle("btn-danger", danger);
    dialogOk.classList.toggle("btn-primary", !danger);
    dialog.hidden = false;
    (value === null ? dialogOk : dialogInput).focus();
    dialogInput.select();

    return new Promise(resolve => {
        const close = result => {
            dialog.hidden = true;
            dialogForm.onsubmit = null;
            dialogCancel.onclick = null;
            dialog.onkeydown = null;
            resolve(result);
        };
        dialogForm.onsubmit = e => {
            e.preventDefault();
            if (value === null) return close(true);
            const name = dialogInput.value.trim();
            if (name) close(name);
        };
        dialogCancel.onclick = () => close(null);
        dialog.onkeydown = e => { if (e.key === "Escape") close(null); };
    });
}

async function api(method, url, body) {
    const response = await fetch(url, {
        method,
        headers: body ? { "Content-Type": "application/json" } : undefined,
        body: body ? JSON.stringify(body) : undefined
    });
    if (!response.ok) throw new Error(await response.text() || response.statusText);
    return response.status === 204 ? null : response.json();
}

function renderBoards() {
    const list = document.createElement("div");
    list.className = "board-tab-list";

    boards.forEach(board => {
        const selected = board.id === activeBoardId;
        const tab = document.createElement("div");
        tab.className = "board-tab" + (selected ? " is-selected" : "");
        tab.setAttribute("role", "tab");
        tab.setAttribute("aria-selected", String(selected));
        tab.tabIndex = selected ? 0 : -1;
        tab.title = board.name;
        if (board.id === DEFAULT_BOARD_ID) tab.dataset.default = "";

        const face = document.createElement("div");
        face.className = "board-tab-face";
        const initial = document.createElement("span");
        initial.className = "board-tab-initial";
        initial.textContent = ([...board.name][0] ?? "?").toUpperCase();
        face.appendChild(initial);
        tab.appendChild(face);

        if (selected && board.id !== DEFAULT_BOARD_ID) {
            const remove = document.createElement("button");
            remove.type = "button";
            remove.className = "board-tab-close";
            remove.textContent = "\u00d7";
            remove.title = "Delete board";
            remove.setAttribute("aria-label", `Delete board ${board.name}`);
            remove.onclick = e => { e.stopPropagation(); deleteBoard(board); };
            tab.appendChild(remove);
        }

        tab.onclick = () => { if (!selected) switchBoard(board.id); };
        tab.ondblclick = () => { if (selected) renameBoard(board); };
        tab.onkeydown = e => {
            if (e.key === "Enter" || e.key === " ") { e.preventDefault(); if (!selected) switchBoard(board.id); }
        };
        list.appendChild(tab);
    });

    const add = document.createElement("div");
    add.className = "board-tab board-tab-add";
    add.setAttribute("role", "button");
    add.tabIndex = 0;
    add.title = "New board";
    add.setAttribute("aria-label", "New board");
    add.innerHTML = '<div class="board-tab-face"><span class="board-tab-initial">+</span></div>';
    add.onclick = createBoard;
    add.onkeydown = e => { if (e.key === "Enter" || e.key === " ") { e.preventDefault(); createBoard(); } };
    list.appendChild(add);

    boardTabs.replaceChildren(list);
}
async function switchBoard(id) {
    localStorage.setItem(ACTIVE_BOARD_KEY, id);
    activeBoardId = id;
    renderBoards();
    applyBoardBackground(id);
    await loadBoardNotes(id);
}

async function createBoard() {
    const name = await showDialog({ title: "New board", value: "", okLabel: "Create" });
    if (!name) return;
    try {
        const board = await api("POST", "/boards", { name });
        boards.push(board);
        await switchBoard(board.id);
    } catch (e) {
        console.error("Failed to create board:", e);
    }
}

async function renameBoard(board) {
    const name = await showDialog({ title: "Rename board", value: board.name, okLabel: "Rename" });
    if (!name || name === board.name) return;
    try {
        board.name = (await api("PATCH", `/boards/${board.id}`, { name })).name;
        renderBoards();
    } catch (e) {
        console.error("Failed to rename board:", e);
    }
}

async function deleteBoard(board) {
    const ok = await showDialog({
        title: "Delete board?",
        text: `"${board.name}" and all of its notes will be permanently deleted.`,
        okLabel: "Delete",
        danger: true
    });
    if (!ok) return;
    try {
        await api("DELETE", `/boards/${board.id}`);
        boards = boards.filter(b => b.id !== board.id);
        if (board.id === activeBoardId) {
            await switchBoard(boards[0].id);
        } else {
            renderBoards();
        }
    } catch (e) {
        console.error("Failed to delete board:", e);
    }
}

async function initBoards() {
    boards = await api("GET", "/boards");
    const saved = localStorage.getItem(ACTIVE_BOARD_KEY);
    const initial = boards.find(b => b.id === saved) ?? boards[0];
    await switchBoard(initial.id);
}

window.addEventListener("load", initBoards);
