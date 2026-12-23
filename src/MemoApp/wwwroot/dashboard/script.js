
const logoutButton = document.getElementById("logoutButton");
const changeBackgroundButton = document.getElementById("changeBackground");

const fileInput = document.getElementById('fileInput');

logoutButton.addEventListener("click", async () => {
    window.location.href = "/logout";
});

changeBackgroundButton.addEventListener("click", () => {
    fileInput.click();
});

fileInput.addEventListener("change", async (event) => {
    const file = event.target.files[0];
    fileInput.value = "";
    if (!file) return;

    const boardId = activeBoardId;
    const formData = new FormData();
    formData.append("image", file);

    try {
        await fetch(`/ui/background?boardId=${encodeURIComponent(boardId)}`, {
            method: 'POST',
            body: formData
        });
    } catch (error) {
        console.error("Error uploading file:", error);
    }

    await applyBoardBackground(boardId);
});

// Backgrounds are per board; boards without an upload show the app's default look (no inline image).
// backgroundRequest guards against a slow response for a board the user has already switched away from.
let backgroundRequest = 0;

function clearBackground() {
    for (const prop of ["backgroundImage", "backgroundSize", "backgroundPosition", "backgroundRepeat"]) {
        document.body.style[prop] = "";
    }
}

async function applyBoardBackground(boardId) {
    const request = ++backgroundRequest;
    clearBackground();
    try {
        const response = await fetch(`/ui/background?boardId=${encodeURIComponent(boardId)}`);
        if (!response.ok || request !== backgroundRequest) return;

        const imageUrl = await response.text();
        if (imageUrl && request === backgroundRequest) {
            document.body.style.backgroundImage = `url('${imageUrl}')`;
            document.body.style.backgroundSize = "cover";
            document.body.style.backgroundPosition = "center";
            document.body.style.backgroundRepeat = "no-repeat";
        }
    } catch (error) {
        console.error("Error setting background:", error);
    }
}