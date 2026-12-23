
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

// Notes use page coordinates and may go partly off the screen edges or under the fixed rail (which is on top);
// only the dragging pointer is blocked at the rail's right edge.
const sideRail = document.getElementById("sideRail");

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
        let done = false;
        // Virtual cursor: confined to the viewport and, on the left, to the rail's right edge (like a screen edge).
        let vx = event.clientX;
        let vy = event.clientY;
        const minX = () => Math.ceil(sideRail.getBoundingClientRect().right);
        const cursor = document.createElement("div");
        cursor.className = "drag-cursor";
        noteDiv.style.setProperty("--ball-dx", (shiftX - noteDiv.offsetWidth / 2) + "px");
        noteDiv.style.setProperty("--ball-dy", (shiftY - noteDiv.offsetHeight / 2) + "px");

        noteDiv.setPointerCapture(event.pointerId);
        noteDiv.classList.add("dragging");

        // A mouse is locked to the page while dragging so it cannot leave the window (e.g. onto a second monitor);
        // the real cursor is hidden and replaced by .drag-cursor. If the lock is unavailable or denied, the
        // pointer stays captured and its position is clamped instead.
        const locked = () => document.pointerLockElement === noteDiv;
        if (event.pointerType === "mouse" && noteDiv.requestPointerLock) {
            try {
                Promise.resolve(noteDiv.requestPointerLock()).catch(() => {});
            } catch { /* fall back to clamping */ }
        }

        // Releasing the lock (Escape) or losing focus ends the drag like a release.
        let wasLocked = false;
        const onLockChange = () => {
            if (locked()) wasLocked = true;
            else if (wasLocked) finish({ type: "pointercancel" });
        };
        const onBlur = () => finish({ type: "pointercancel" });
        document.addEventListener("pointerlockchange", onLockChange);
        window.addEventListener("blur", onBlur);

        noteDiv.onpointermove = function(e) {
            if (locked()) {
                vx += e.movementX;
                vy += e.movementY;
                if (!cursor.isConnected) document.body.appendChild(cursor);
            } else {
                vx = e.clientX;
                vy = e.clientY;
            }
            vx = Math.min(Math.max(vx, minX()), window.innerWidth - 1);
            vy = Math.min(Math.max(vy, 0), window.innerHeight - 1);
            cursor.style.left = vx + "px";
            cursor.style.top = vy + "px";

            overBin = isOverBin(vx, vy);
            // The note keeps its grab offset from the virtual cursor and may extend past the edges; over the bin
            // it shrinks into a ball centred on the cursor.
            noteDiv.style.left = vx + window.scrollX - shiftX + "px";
            noteDiv.style.top = vy + window.scrollY - shiftY + "px";
            noteDiv.classList.toggle("crumbling", overBin);
            recycleBin.classList.toggle("active", overBin);
        };

        const finish = function(e) {
            if (done) return;
            done = true;
            document.removeEventListener("pointerlockchange", onLockChange);
            window.removeEventListener("blur", onBlur);
            document.exitPointerLock();
            cursor.remove();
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
