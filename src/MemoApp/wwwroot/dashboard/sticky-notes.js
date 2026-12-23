
// Id of the board whose notes are shown; set by boards.js
let activeBoardId = null;
let loadToken = 0;

async function loadBoardNotes(boardId) {
    const token = ++loadToken;
    activeBoardId = boardId;
    document.querySelectorAll(".note").forEach(n => n.remove());

    const response = await fetch(`/memo/all?boardId=${encodeURIComponent(boardId)}`);
    const memos = await response.json();

    // Ignore a stale response if the user switched boards meanwhile
    if (token !== loadToken) return;
    memos.forEach(memo => createStickyNote(memo));
}

// Function to create and display a sticky note
function createStickyNote(noteData) {
    const noteDiv = document.createElement("div");
    noteDiv.classList.add("note");

    noteDiv.classList.add(noteData.type);

    // Set position from data
    noteDiv.style.left = noteData.x + "px";
    noteDiv.style.top = noteData.y + "px";

    const title = document.createElement("h4");
    title.innerText = noteData.title;

    const content = document.createElement("p");
    content.innerText = noteData.content;

    noteDiv.appendChild(title);
    noteDiv.appendChild(content);

    document.body.appendChild(noteDiv);

    noteDiv.noteData = noteData;
    makeNoteDraggable(noteDiv, noteData);
}

// Ask the server to cascade the active board's notes (one cascade per type, coordinates computed server-side from the
// viewport size), then reload them with GET /memo/all. The first note of each type is on top of its cascade and
// sticky notes sit above big sheets; --stack stays below the recycle bin's z-index.
async function cleanUpNotes() {
    if (!activeBoardId) return;
    const boardId = activeBoardId;
    const response = await fetch(`/boards/${encodeURIComponent(boardId)}/cleanup`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ width: window.innerWidth, height: window.innerHeight })
    });
    if (!response.ok) {
        console.error(`Failed to clean up notes (${response.status})`);
        return;
    }

    const old = new Map([...document.querySelectorAll(".note")].filter(n => n.noteData).map(n => [n.noteData.id, n]));
    const reloaded = await fetch(`/memo/all?boardId=${encodeURIComponent(boardId)}`);
    if (!reloaded.ok || boardId !== activeBoardId) return;
    const memos = await reloaded.json();
    if (boardId !== activeBoardId) return;

    // Move existing elements (so the CSS transition animates) and add any that are new
    const sheets = memos.filter(m => m.type === "BigSheet");
    const stickies = memos.filter(m => m.type !== "BigSheet");
    const stack = new Map();
    [[sheets, 0], [stickies, sheets.length]].forEach(([list, base]) =>
        list.forEach((m, i) => stack.set(m.id, Math.max(1, Math.min(base + list.length - i, 800)))));

    memos.forEach(memo => {
        let noteDiv = old.get(memo.id);
        if (!noteDiv) {
            createStickyNote(memo);
            noteDiv = [...document.querySelectorAll(".note")].pop();
        }
        old.delete(memo.id);
        Object.assign(noteDiv.noteData, memo);
        noteDiv.classList.add("tidying");
        noteDiv.style.setProperty("--stack", stack.get(memo.id));
        noteDiv.style.left = memo.x + "px";
        noteDiv.style.top = memo.y + "px";
        setTimeout(() => noteDiv.classList.remove("tidying"), 600);
    });
    old.forEach(n => n.remove());
}
document.getElementById("cleanUpNotes").addEventListener("click", cleanUpNotes);

const recycleBin = document.getElementById("recycleBin");

function isOverBin(clientX, clientY) {
    const r = recycleBin.getBoundingClientRect();
    return clientX >= r.left && clientX <= r.right && clientY >= r.top && clientY <= r.bottom;
}

async function deleteNote(noteDiv, noteData) {
    noteDiv.classList.remove("crumbling");
    noteDiv.classList.add("crumbling-out");
    recycleBin.classList.remove("active");
    recycleBin.classList.add("full");

    setTimeout(() => noteDiv.remove(), 250);

    try {
        await fetch(`/memo/${noteData.id}`, { method: "DELETE" });
    } catch (err) {
        console.error("Failed to delete memo:", err);
    }
}

// Make a note draggable with pointer events (mouse, touch, pen)
function makeNoteDraggable(noteDiv, noteData) {
    noteDiv.onpointerdown = function(event) {
        if (event.pointerType === "mouse" && event.button !== 0) return;

        const rect = noteDiv.getBoundingClientRect();
        const shiftX = event.clientX - rect.left;
        const shiftY = event.clientY - rect.top;
        let overBin = false;
        noteDiv.style.setProperty("--ball-dx", (shiftX - noteDiv.offsetWidth / 2) + "px");
        noteDiv.style.setProperty("--ball-dy", (shiftY - noteDiv.offsetHeight / 2) + "px");

        noteDiv.setPointerCapture(event.pointerId);
        noteDiv.classList.add("dragging");

        noteDiv.onpointermove = function(e) {
            overBin = isOverBin(e.clientX, e.clientY);
            noteDiv.style.left = e.pageX - shiftX + "px";
            noteDiv.style.top = e.pageY - shiftY + "px";
            noteDiv.classList.toggle("crumbling", overBin);
            recycleBin.classList.toggle("active", overBin);
        };

        const finish = function(e) {
            noteDiv.onpointermove = null;
            noteDiv.onpointerup = null;
            noteDiv.onpointercancel = null;
            noteDiv.classList.remove("dragging");
            recycleBin.classList.remove("active");

            if (e.type === "pointerup" && overBin) {
                deleteNote(noteDiv, noteData);
                return;
            }

            noteDiv.classList.remove("crumbling");
            noteData.x = parseInt(noteDiv.style.left);
            noteData.y = parseInt(noteDiv.style.top);
            updateCoordinates(noteData);
        };

        noteDiv.onpointerup = finish;
        noteDiv.onpointercancel = finish;
    };

    noteDiv.ondragstart = function() {
        return false;
    };
}
async function updateCoordinates(noteData) {
    await fetch("/memo/coordinates", {
        method: "PATCH",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(noteData)
    });
}

const newNoteButton = document.getElementById("newNoteButton");
const titleInput = document.getElementById("noteTitle");
const contentInput = document.getElementById("noteContent");

// Event listener for the button
newNoteButton.addEventListener("click", async () => {
    const newMemo = {
        title: titleInput.value,
        content: contentInput.value,
        x: Math.round(window.innerWidth / 2),
        y: Math.round(window.innerHeight / 2),
        type: currentNoteType,
        boardId: activeBoardId
    };

    const response = await fetch("/memo/", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(newMemo)
    });

    const savedMemo = await response.json();

    if (savedMemo.boardId === activeBoardId) createStickyNote(savedMemo);

    titleInput.value = "";
    contentInput.value = "";
});
