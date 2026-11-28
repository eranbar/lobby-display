// English Coach - Step 3: voice conversation using the BROWSER's built-in speech APIs.
// Flow: mic -> text -> POST /chat -> reply text -> spoken aloud -> ready for next turn.
'use strict';

const chatEl = document.getElementById('chat');
const statusEl = document.getElementById('status');
const micBtn = document.getElementById('mic');

// Conversation history; sent to the server on every turn (server is stateless).
const history = [];

// Browser speech recognition (Chrome/Edge expose it as webkitSpeechRecognition).
const Recognition = window.SpeechRecognition || window.webkitSpeechRecognition;
if (!Recognition) {
  statusEl.textContent = 'Speech recognition is not supported here. Use Chrome or Edge.';
  micBtn.disabled = true;
}

function log(...args) { console.log('[EnglishCoach]', ...args); }

function addMessage(role, text) {
  const div = document.createElement('div');
  div.className = `msg ${role}`;
  div.textContent = text;
  chatEl.appendChild(div);
  chatEl.scrollTop = chatEl.scrollHeight;
}

// Listen once; resolves with the recognized text.
function listen() {
  return new Promise((resolve, reject) => {
    const rec = new Recognition();
    rec.lang = 'en-US';
    rec.interimResults = false;
    rec.onresult = e => resolve(e.results[0][0].transcript);
    rec.onerror = e => reject(new Error(e.error));
    rec.onend = () => resolve(null); // ended with no result (silence)
    rec.start();
  });
}

// Speak text aloud; resolves when finished.
function speak(text) {
  return new Promise(resolve => {
    const u = new SpeechSynthesisUtterance(text);
    u.lang = 'en-US';
    u.onend = resolve;
    u.onerror = resolve;
    speechSynthesis.speak(u);
  });
}

// One full conversation turn.
async function takeTurn() {
  micBtn.disabled = true;
  micBtn.classList.add('listening');
  statusEl.textContent = 'Listening...';
  try {
    const heard = await listen();
    micBtn.classList.remove('listening');
    if (!heard) { statusEl.textContent = "I didn't hear anything. Try again."; return; }
    log('Heard:', heard);

    addMessage('user', heard);
    history.push({ role: 'user', content: heard });

    statusEl.textContent = 'Thinking...';
    const res = await fetch('/chat', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ messages: history })
    });
    if (!res.ok) throw new Error(`Server error ${res.status}`);
    const { reply } = await res.json();
    log('Reply:', reply);

    addMessage('assistant', reply);
    history.push({ role: 'assistant', content: reply });

    statusEl.textContent = 'Speaking...';
    await speak(reply);
    statusEl.textContent = 'Your turn - press the mic.';
  } catch (err) {
    console.error('[EnglishCoach] Turn failed', err);
    statusEl.textContent = `Problem: ${err.message}`;
  } finally {
    micBtn.classList.remove('listening');
    micBtn.disabled = false;
  }
}

micBtn.addEventListener('click', takeTurn);
