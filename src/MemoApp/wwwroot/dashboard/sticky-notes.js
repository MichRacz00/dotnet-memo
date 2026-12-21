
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

// The board is the positioning context for notes: coordinates are relative to it and clamped inside it,
// so a note can never sit over the side rail.
const board = document.getElementById("board");

function clampToBoard(noteDiv) {
    const maxX = Math.max(0, board.clientWidth - noteDiv.offsetWidth);
    const maxY = Math.max(0, board.clientHeight - noteDiv.offsetHeight);
    noteDiv.style.left = Math.min(Math.max(0, parseInt(noteDiv.style.left) || 0), maxX) + "px";
    noteDiv.style.top = Math.min(Math.max(0, parseInt(noteDiv.style.top) || 0), maxY) + "px";
}

window.addEventListener("resize", () => document.querySelectorAll(".note").forEach(clampToBoard));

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

    board.appendChild(noteDiv);
    clampToBoard(noteDiv); // saved coordinates may lie outside the current board size

    makeNoteDraggable(noteDiv, noteData);
}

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
            const boardRect = board.getBoundingClientRect();
            noteDiv.style.left = e.clientX - boardRect.left - shiftX + "px";
            noteDiv.style.top = e.clientY - boardRect.top - shiftY + "px";

            overBin = isOverBin(e.clientX, e.clientY);
            // While over the bin the note shrinks into a ball centred on the cursor, so its (unscaled) box
            // must follow the cursor unclamped; the board clips any overflow.
            if (!overBin) clampToBoard(noteDiv);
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
        x: Math.round(board.clientWidth / 2),
        y: Math.round(board.clientHeight / 2),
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
