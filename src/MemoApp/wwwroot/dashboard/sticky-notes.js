
async function init() {
    const response = await fetch("/memo/all", {
        method: "GET"
    });

    const allMemos = await response.json();

    allMemos.forEach(memo => {
        createStickyNote(memo);
    });
}

// Function to create and display a sticky note
function createStickyNote(noteData) {
    const noteDiv = document.createElement("div");
    noteDiv.classList.add("note");

    noteDiv.classList.add(noteData.type);

    // Set position from data
    noteDiv.style.left = noteData.x + "px";
    noteDiv.style.top = noteData.y + "px";

    const deleteBtn = document.createElement("button");
    deleteBtn.innerText = "×";
    deleteBtn.addEventListener("click", async (e) => {
        e.stopPropagation();
        document.body.removeChild(noteDiv);

        try {
            await fetch(`/memo/${noteData.id}`, { method: "DELETE" });
        } catch (err) {
            console.error("Failed to delete memo:", err);
        }
    });

    const title = document.createElement("h4");
    title.innerText = noteData.title;

    const content = document.createElement("p");
    content.innerText = noteData.content;

    noteDiv.appendChild(deleteBtn);
    noteDiv.appendChild(title);
    noteDiv.appendChild(content);

    document.body.appendChild(noteDiv);

    makeNoteDraggable(noteDiv, noteData);
}

// Function to make a note draggable (same as before)
function makeNoteDraggable(noteDiv, noteData) {
    noteDiv.onmousedown = function(event) {
        let shiftX = event.clientX - noteDiv.getBoundingClientRect().left;
        let shiftY = event.clientY - noteDiv.getBoundingClientRect().top;

        function moveAt(pageX, pageY) {
            noteDiv.style.left = pageX - shiftX + "px";
            noteDiv.style.top = pageY - shiftY + "px";
        }

        function onMouseMove(event) {
            moveAt(event.pageX, event.pageY);
        }

        document.addEventListener("mousemove", onMouseMove);

        noteDiv.onmouseup = function() {
            document.removeEventListener("mousemove", onMouseMove);
            noteDiv.onmouseup = null;

            noteData.x = parseInt(noteDiv.style.left);
            noteData.y = parseInt(noteDiv.style.top);
            updateCoordinates(noteData);
        };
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

window.addEventListener("load", () => {
    init();
});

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
        type: currentNoteType
    };

    const response = await fetch("/memo/", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(newMemo)
    });

    const savedMemo = await response.json();

    createStickyNote(savedMemo);

    titleInput.value = "";
    contentInput.value = "";
});
