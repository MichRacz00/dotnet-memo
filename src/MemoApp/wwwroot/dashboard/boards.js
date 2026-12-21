// Boards: side rail with switch / create / rename / delete. Notes are loaded by sticky-notes.js.
const boardList = document.getElementById("boardList");
const addBoardButton = document.getElementById("addBoard");
const ACTIVE_BOARD_KEY = "memo.activeBoard";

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
    boardList.replaceChildren();
    boards.forEach(board => {
        const item = document.createElement("li");
        item.className = "board-item";

        const select = document.createElement("button");
        select.className = "btn board-select" + (board.id === activeBoardId ? " is-active" : "");
        select.textContent = board.name;
        select.title = board.name;
        select.onclick = () => switchBoard(board.id);

        const rename = document.createElement("button");
        rename.className = "btn btn-ghost board-action";
        rename.textContent = "✎";
        rename.title = "Rename board";
        rename.onclick = () => renameBoard(board);

        const remove = document.createElement("button");
        remove.className = "btn btn-ghost board-action";
        remove.textContent = "🗑";
        remove.title = "Delete board";
        remove.disabled = boards.length <= 1;
        remove.onclick = () => deleteBoard(board);

        item.append(select, rename, remove);
        boardList.appendChild(item);
    });
}

async function switchBoard(id) {
    localStorage.setItem(ACTIVE_BOARD_KEY, id);
    activeBoardId = id;
    renderBoards();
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

addBoardButton.addEventListener("click", createBoard);
window.addEventListener("load", initBoards);
