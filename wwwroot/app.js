const EMPTY_STRING = "";
const NOT_FOUND_INDEX = -1;
const MINIMUM_MOVES_COUNT = 3;
const EVEN_DIVISOR = 2;
const HEX_RADIX = 16;
const HEX_PAD_LENGTH = 2;
const HEX_PAD_CHAR = "0";
const SORTABLE_ANIMATION_MILLISECONDS = 150;
const SINGLE_MOVE_COUNT = 1;
const TWO_MOVES_COUNT = 2;

const gameState = {
    defaultMoves: [],
    moves: [],
    roundId: EMPTY_STRING,
    currentHmac: EMPTY_STRING,
    lastRoundResult: null,
    draftMoves: [],
    sortableInstance: null,
    isPlaying: false,
    isGenerating: false,
    isAskingBot: false
};

document.addEventListener("DOMContentLoaded", initializeApplication);

async function initializeApplication() {
    lucide.createIcons();
    bindEventListeners();
    await loadConfiguration();
}

function bindEventListeners() {
    const modalElement = document.getElementById("settingsModal");
    document.getElementById("openSettingsButton").addEventListener("click", openSettingsModal);
    document.getElementById("closeSettingsButton").addEventListener("click", closeSettingsModal);
    document.getElementById("cancelSettingsButton").addEventListener("click", closeSettingsModal);
    modalElement.addEventListener("click", (event) => {
        if (event.target === modalElement) {
            closeSettingsModal();
        }
    });
    document.addEventListener("keydown", (event) => {
        if (event.key === "Escape" && !modalElement.classList.contains("hidden")) {
            closeSettingsModal();
        }
    });
    document.getElementById("addMoveButton").addEventListener("click", () => addGeneratedDraftMoves(SINGLE_MOVE_COUNT));
    document.getElementById("addTwoMovesButton").addEventListener("click", () => addGeneratedDraftMoves(TWO_MOVES_COUNT));
    document.getElementById("resetDefaultsButton").addEventListener("click", resetDraftMoves);
    document.getElementById("saveSettingsButton").addEventListener("click", saveSettings);
    document.getElementById("verifyHmacButton").addEventListener("click", verifyHmacInBrowser);
    document.getElementById("botForm").addEventListener("submit", handleBotSubmit);
}

async function loadConfiguration() {
    try {
        const response = await fetch("/api/config");
        const configuration = await response.json();
        if (!response.ok) {
            showGameError(configuration.error || "Failed to load configuration.");
            return;
        }
        gameState.defaultMoves = [...configuration.defaultMoves];
        gameState.moves = [...configuration.defaultMoves];
        renderMainGameView();
        appendBotMessage("Bot", "Ask about matchups, rules, or strategy.");
        await startNewRound();
    } catch {
        showGameError("Unable to reach server.");
    }
}

async function startNewRound() {
    const hmacDisplay = document.getElementById("currentHmacDisplay");
    hmacDisplay.textContent = "Generating...";
    try {
        const response = await fetch("/api/round/start", {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify({ moves: gameState.moves })
        });
        const payload = await response.json();
        if (!response.ok) {
            hmacDisplay.textContent = payload.error || "Failed to start round.";
            return;
        }
        gameState.roundId = payload.roundId;
        gameState.currentHmac = payload.hmac;
        hmacDisplay.textContent = payload.hmac;
    } catch {
        hmacDisplay.textContent = "Network error while starting round.";
    }
}

async function playMove(playerMove) {
    if (gameState.isPlaying || !gameState.roundId) {
        return;
    }
    clearGameError();
    gameState.isPlaying = true;
    toggleMoveButtons(true);
    try {
        const response = await fetch("/api/round/play", {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify({ roundId: gameState.roundId, playerMove: playerMove })
        });
        const payload = await response.json();
        if (!response.ok) {
            showGameError(payload.error || "Failed to play round.");
            await startNewRound();
            return;
        }
        gameState.lastRoundResult = payload;
        renderLastRoundResult();
        await startNewRound();
    } catch {
        showGameError("Network error while playing round.");
    } finally {
        gameState.isPlaying = false;
        toggleMoveButtons(false);
    }
}

function showGameError(message) {
    const banner = document.getElementById("gameErrorBanner");
    banner.textContent = message;
    banner.classList.remove("hidden");
}

function clearGameError() {
    const banner = document.getElementById("gameErrorBanner");
    banner.textContent = EMPTY_STRING;
    banner.classList.add("hidden");
}

function toggleMoveButtons(disabled) {
    const buttons = document.querySelectorAll("#moveButtonsContainer button");
    buttons.forEach((button) => {
        button.disabled = disabled;
    });
}

function renderMainGameView() {
    document.getElementById("movesCountBadge").textContent = String(gameState.moves.length);
    const buttonsContainer = document.getElementById("moveButtonsContainer");
    buttonsContainer.innerHTML = EMPTY_STRING;
    gameState.moves.forEach((moveName) => {
        const button = document.createElement("button");
        button.type = "button";
        button.className = "bg-white hover:bg-zinc-900 hover:text-white border border-zinc-200 text-zinc-900 rounded-lg px-5 py-2.5 text-sm font-medium transition-colors shadow-sm cursor-pointer";
        button.textContent = moveName;
        button.addEventListener("click", () => playMove(moveName));
        buttonsContainer.appendChild(button);
    });
    renderRulesList(gameState.moves, document.getElementById("rulesSummaryContainer"));
    renderQuickPrompts();
}

function renderLastRoundResult() {
    const result = gameState.lastRoundResult;
    if (!result) {
        return;
    }
    document.getElementById("resultCard").classList.remove("hidden");
    const badge = document.getElementById("resultBadge");
    if (result.result === "Win") {
        badge.className = "px-3 py-1 rounded-md text-xs font-semibold border bg-emerald-50 text-emerald-700 border-emerald-200";
        badge.textContent = "Win";
    } else if (result.result === "Lose") {
        badge.className = "px-3 py-1 rounded-md text-xs font-semibold border bg-rose-50 text-rose-700 border-rose-200";
        badge.textContent = "Lose";
    } else {
        badge.className = "px-3 py-1 rounded-md text-xs font-semibold border bg-zinc-100 text-zinc-700 border-zinc-200";
        badge.textContent = "Draw";
    }
    document.getElementById("playerMoveResult").textContent = result.playerMove;
    document.getElementById("computerMoveResult").textContent = result.computerMove;
    document.getElementById("proofMoveDisplay").textContent = result.computerMove;
    document.getElementById("proofKeyDisplay").textContent = result.key;
    document.getElementById("proofHmacDisplay").textContent = result.hmac;
    document.getElementById("verificationStatus").textContent = EMPTY_STRING;
    lucide.createIcons();
}

async function verifyHmacInBrowser() {
    const result = gameState.lastRoundResult;
    const statusElement = document.getElementById("verificationStatus");
    if (!result) {
        return;
    }
    if (!window.crypto || !window.crypto.subtle) {
        statusElement.className = "text-xs text-amber-700 font-medium pt-1";
        statusElement.textContent = "WebCrypto requires HTTPS or localhost.";
        return;
    }
    const computedHex = await computeBrowserHmacSha256(result.key, result.computerMove);
    if (computedHex === result.hmac) {
        statusElement.className = "text-xs text-emerald-700 font-medium pt-1";
        statusElement.textContent = `Verified: HMAC matches (${computedHex})`;
    } else {
        statusElement.className = "text-xs text-rose-700 font-medium pt-1";
        statusElement.textContent = `Mismatch: computed ${computedHex}`;
    }
}

async function computeBrowserHmacSha256(key, message) {
    const encoder = new TextEncoder();
    const cryptoKey = await window.crypto.subtle.importKey(
        "raw",
        encoder.encode(key),
        { name: "HMAC", hash: "SHA-256" },
        false,
        ["sign"]
    );
    const signatureBuffer = await window.crypto.subtle.sign(
        "HMAC",
        cryptoKey,
        encoder.encode(message)
    );
    return Array.from(new Uint8Array(signatureBuffer))
        .map((byteValue) => byteValue.toString(HEX_RADIX).padStart(HEX_PAD_LENGTH, HEX_PAD_CHAR))
        .join(EMPTY_STRING);
}

function renderRulesList(moves, container) {
    container.innerHTML = EMPTY_STRING;
    const count = moves.length;
    const half = (count - 1) / EVEN_DIVISOR;
    moves.forEach((moveName, moveIndex) => {
        const beatsList = [];
        for (let offset = 1; offset <= half; offset++) {
            const targetIndex = (moveIndex - offset + count) % count;
            beatsList.push(moves[targetIndex]);
        }
        const row = document.createElement("div");
        const strong = document.createElement("span");
        strong.className = "font-semibold text-zinc-900";
        strong.textContent = `${moveIndex + 1}. ${moveName}`;
        row.appendChild(strong);
        row.appendChild(document.createTextNode(` beats ${beatsList.join(", ")}`));
        container.appendChild(row);
    });
}

function openSettingsModal() {
    gameState.draftMoves = [...gameState.moves];
    renderSettingsMovesList();
    document.getElementById("settingsModal").classList.remove("hidden");
}

function closeSettingsModal() {
    document.getElementById("settingsModal").classList.add("hidden");
}

function renderSettingsMovesList() {
    const listContainer = document.getElementById("settingsMovesList");
    listContainer.innerHTML = EMPTY_STRING;
    gameState.draftMoves.forEach((moveName, moveIndex) => {
        const item = createSettingsMoveRow(moveName, moveIndex, listContainer);
        listContainer.appendChild(item);
    });
    lucide.createIcons();
    initializeSortable(listContainer);
    validateSettingsAndPreview();
}

function createSettingsMoveRow(moveName, moveIndex, listContainer) {
    const item = document.createElement("div");
    item.className = "bg-zinc-50 border border-zinc-200 rounded-lg p-2 flex items-center gap-2";
    const handle = document.createElement("span");
    handle.className = "drag-handle text-zinc-400 hover:text-zinc-700 px-1 flex items-center";
    handle.innerHTML = "<i data-lucide=\"grip-vertical\" class=\"w-4 h-4\"></i>";
    const orderBadge = document.createElement("span");
    orderBadge.className = "order-number text-xs font-mono text-zinc-500 w-6 text-center";
    orderBadge.textContent = `${moveIndex + 1}.`;
    const input = document.createElement("input");
    input.type = "text";
    input.className = "move-name-input flex-1 bg-white border border-zinc-300 rounded-md px-2.5 py-1.5 text-xs sm:text-sm text-zinc-900 focus:outline-none focus:border-zinc-900 focus:ring-1 focus:ring-zinc-900";
    input.value = moveName;
    input.addEventListener("input", () => {
        syncDraftMovesFromDom();
        validateSettingsAndPreview();
    });
    const removeButton = document.createElement("button");
    removeButton.type = "button";
    removeButton.className = "text-zinc-400 hover:text-rose-600 p-1.5 rounded-md hover:bg-rose-50 transition-colors cursor-pointer";
    removeButton.innerHTML = "<i data-lucide=\"trash-2\" class=\"w-4 h-4\"></i>";
    removeButton.addEventListener("click", () => {
        syncDraftMovesFromDom();
        const currentIndex = Array.from(listContainer.children).indexOf(item);
        if (currentIndex !== NOT_FOUND_INDEX) {
            gameState.draftMoves.splice(currentIndex, 1);
            renderSettingsMovesList();
        }
    });
    item.appendChild(handle);
    item.appendChild(orderBadge);
    item.appendChild(input);
    item.appendChild(removeButton);
    return item;
}

function initializeSortable(listContainer) {
    if (gameState.sortableInstance) {
        gameState.sortableInstance.destroy();
    }
    gameState.sortableInstance = new Sortable(listContainer, {
        animation: SORTABLE_ANIMATION_MILLISECONDS,
        handle: ".drag-handle",
        onEnd: () => {
            syncDraftMovesFromDom();
            updateOrderBadges();
            validateSettingsAndPreview();
        }
    });
}

function syncDraftMovesFromDom() {
    const inputs = document.querySelectorAll("#settingsMovesList .move-name-input");
    gameState.draftMoves = Array.from(inputs).map((input) => input.value);
}

function updateOrderBadges() {
    const badges = document.querySelectorAll("#settingsMovesList .order-number");
    badges.forEach((badge, position) => {
        badge.textContent = `${position + 1}.`;
    });
}

function validateSettingsAndPreview() {
    const alertBox = document.getElementById("settingsValidationAlert");
    const saveButton = document.getElementById("saveSettingsButton");
    const previewContainer = document.getElementById("settingsRulesPreview");
    const cleaned = gameState.draftMoves.map((name) => name.trim());
    const uniqueSet = new Set(cleaned.map((name) => name.toLowerCase()));
    const validationError = getSettingsValidationError(cleaned, uniqueSet);
    if (validationError) {
        alertBox.textContent = validationError;
        alertBox.classList.remove("hidden");
        saveButton.disabled = true;
        previewContainer.textContent = "Adjust move count or names to preview rules.";
    } else {
        alertBox.classList.add("hidden");
        saveButton.disabled = false;
        renderRulesList(cleaned, previewContainer);
    }
}

function getSettingsValidationError(cleanedMoves, uniqueSet) {
    if (cleanedMoves.some((name) => name.length === 0)) {
        return "All moves must have non-empty names.";
    }
    if (uniqueSet.size !== cleanedMoves.length) {
        return "All move names must be unique.";
    }
    if (cleanedMoves.length < MINIMUM_MOVES_COUNT || cleanedMoves.length % EVEN_DIVISOR === 0) {
        return `Currently ${cleanedMoves.length} moves. Use an odd number >= ${MINIMUM_MOVES_COUNT}.`;
    }
    return EMPTY_STRING;
}

async function addGeneratedDraftMoves(count) {
    if (gameState.isGenerating) {
        return;
    }
    syncDraftMovesFromDom();
    gameState.isGenerating = true;
    toggleAddMoveButtons(true);
    try {
        const response = await fetch("/api/moves/generate", {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify({ existingMoves: gameState.draftMoves, count: count })
        });
        const payload = await response.json();
        if (response.ok && Array.isArray(payload.names)) {
            gameState.draftMoves.push(...payload.names);
            renderSettingsMovesList();
        }
    } finally {
        gameState.isGenerating = false;
        toggleAddMoveButtons(false);
    }
}

function toggleAddMoveButtons(disabled) {
    document.getElementById("addMoveButton").disabled = disabled;
    document.getElementById("addTwoMovesButton").disabled = disabled;
}

function resetDraftMoves() {
    gameState.draftMoves = [...gameState.defaultMoves];
    renderSettingsMovesList();
}

async function saveSettings() {
    syncDraftMovesFromDom();
    gameState.moves = gameState.draftMoves.map((name) => name.trim());
    gameState.lastRoundResult = null;
    clearGameError();
    document.getElementById("resultCard").classList.add("hidden");
    closeSettingsModal();
    renderMainGameView();
    await startNewRound();
}

function renderQuickPrompts() {
    const container = document.getElementById("quickPromptsContainer");
    container.innerHTML = EMPTY_STRING;
    const firstMove = gameState.moves[0];
    const secondMove = gameState.moves[1];
    if (!firstMove || !secondMove) {
        return;
    }
    const prompts = [
        `What wins against ${firstMove}?`,
        `Does ${secondMove} beat ${firstMove}?`,
        "Best strategy?"
    ];
    prompts.forEach((promptText) => {
        const chip = document.createElement("button");
        chip.type = "button";
        chip.className = "bg-zinc-100 hover:bg-zinc-200 border border-zinc-200 text-zinc-700 rounded-md px-2.5 py-1 text-xs transition-colors cursor-pointer";
        chip.textContent = promptText;
        chip.addEventListener("click", () => sendQuestionToBot(promptText));
        container.appendChild(chip);
    });
}

async function handleBotSubmit(event) {
    event.preventDefault();
    if (gameState.isAskingBot) {
        return;
    }
    const input = document.getElementById("botQuestionInput");
    const question = input.value.trim();
    if (!question) {
        return;
    }
    input.value = EMPTY_STRING;
    await sendQuestionToBot(question);
}

async function sendQuestionToBot(question) {
    if (gameState.isAskingBot) {
        return;
    }
    gameState.isAskingBot = true;
    document.getElementById("botSubmitButton").disabled = true;
    appendBotMessage("You", question);
    const pendingBubble = appendBotMessage("Bot", "Thinking...");
    try {
        const response = await fetch("/api/bot/ask", {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify({ question: question, moves: gameState.moves })
        });
        const payload = await response.json();
        pendingBubble.textContent = payload.answer || payload.error || "Could not answer.";
    } catch {
        pendingBubble.textContent = "Network error while contacting Help Bot.";
    } finally {
        gameState.isAskingBot = false;
        document.getElementById("botSubmitButton").disabled = false;
    }
}

function appendBotMessage(sender, message) {
    const container = document.getElementById("botMessagesContainer");
    const wrapper = document.createElement("div");
    wrapper.className = sender === "You" ? "flex justify-end" : "flex justify-start";
    const bubble = document.createElement("div");
    bubble.className = sender === "You"
        ? "max-w-[85%] rounded-lg px-3 py-2 bg-zinc-900 text-white text-xs leading-relaxed"
        : "max-w-[85%] rounded-lg px-3 py-2 bg-white border border-zinc-200 text-zinc-800 text-xs leading-relaxed shadow-sm";
    bubble.textContent = message;
    wrapper.appendChild(bubble);
    container.appendChild(wrapper);
    container.scrollTop = container.scrollHeight;
    return bubble;
}
