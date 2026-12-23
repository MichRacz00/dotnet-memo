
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

// Cascade all notes of the active board: the first note (DOM/creation order) goes to 20% / 20% of the viewport and
// is on top; each following note sits 3.5% further right and down and one layer lower. Positions are saved.
const CLEANUP_START = 0.2;
const CLEANUP_STEP = 0.035;

async function cleanUpNotes() {
    const notes = [...document.querySelectorAll(".note")].filter(n => n.noteData);
    notes.forEach((noteDiv, i) => {
        noteDiv.classList.add("tidying");
        noteDiv.style.setProperty("--stack", Math.max(1, Math.min(notes.length - i, 800)));
        noteDiv.style.left = Math.round(window.scrollX + window.innerWidth * (CLEANUP_START + CLEANUP_STEP * i)) + "px";
        noteDiv.style.top = Math.round(window.scrollY + window.innerHeight * (CLEANUP_START + CLEANUP_STEP * i)) + "px";
        noteDiv.noteData.x = parseInt(noteDiv.style.left);
        noteDiv.noteData.y = parseInt(noteDiv.style.top);
    });
    setTimeout(() => notes.forEach(n => n.classList.remove("tidying")), 600);

    const results = await Promise.allSettled(notes.map(n => updateCoordinates(n.noteData)));
    const failed = results.filter(r => r.status === "rejected").length;
    if (failed) console.error(`Failed to save the position of ${failed} note(s)`);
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
