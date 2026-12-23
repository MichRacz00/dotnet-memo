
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
        noteDiv.style.setProperty("--ball-dx", (shiftX - noteDiv.offsetWidth / 2) + "px");
        noteDiv.style.setProperty("--ball-dy", (shiftY - noteDiv.offsetHeight / 2) + "px");

        noteDiv.setPointerCapture(event.pointerId);
        noteDiv.classList.add("dragging");

        noteDiv.onpointermove = function(e) {
            overBin = isOverBin(e.clientX, e.clientY);
            // The pointer driving the note stops at the rail's edge (like a screen edge) while the note keeps its grab
            // offset, so it can slide partly under the rail and follows again without lag when the mouse comes back.
            // Over the bin the note shrinks into a ball centred on the cursor, so it follows the raw pointer.
            const pointerX = overBin ? e.clientX : Math.max(e.clientX, Math.ceil(sideRail.getBoundingClientRect().right));
            noteDiv.style.left = e.pageX + (pointerX - e.clientX) - shiftX + "px";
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
