// English Coach - voice conversation.
// Uses Azure Pronunciation Assessment when configured (text + scores), else the browser's speech APIs.
// Flow: mic -> text -> POST /chat -> reply text -> spoken aloud -> ready for next turn.
'use strict';

const chatEl = document.getElementById('chat');
const statusEl = document.getElementById('status');
const micBtn = document.getElementById('mic');

// Conversation history; sent to the server on every turn (server is stateless).
const history = [];

// Browser speech recognition (Chrome/Edge expose it as webkitSpeechRecognition).
const Recognition = window.SpeechRecognition || window.webkitSpeechRecognition;

// Filled at startup if the server has Azure Speech configured.
let azure = null; // { token, region }

async function init() {
  try {
    const cfg = await (await fetch('/speech-token')).json();
    if (cfg.configured) { azure = cfg; log('Using Azure pronunciation assessment'); }
  } catch (e) { console.warn('[EnglishCoach] Azure check failed', e); }
  if (!azure && !Recognition) {
    statusEl.textContent = 'Speech recognition is not supported here. Use Chrome or Edge.';
    micBtn.disabled = true;
  }
}

function log(...args) { console.log('[EnglishCoach]', ...args); }

function addMessage(role, text) {
  const div = document.createElement('div');
  div.className = `msg ${role}`;
  div.textContent = text;
  chatEl.appendChild(div);
  chatEl.scrollTop = chatEl.scrollHeight;
}

// Azure: listen once and return { text, scores } with pronunciation assessment.
function listenAzure() {
  return new Promise(async (resolve, reject) => {
    // Tokens last ~10 minutes, so fetch a fresh one each turn.
    const cfg = await (await fetch('/speech-token')).json();
    if (!cfg.configured) return reject(new Error('Azure token unavailable'));

    const speechConfig = SpeechSDK.SpeechConfig.fromAuthorizationToken(cfg.token, cfg.region);
    speechConfig.speechRecognitionLanguage = 'en-US';
    const audio = SpeechSDK.AudioConfig.fromDefaultMicrophoneInput();
    const recognizer = new SpeechSDK.SpeechRecognizer(speechConfig, audio);

    // Empty reference text = free speech (no script to compare with).
    const pa = new SpeechSDK.PronunciationAssessmentConfig(
      '', SpeechSDK.PronunciationAssessmentGradingSystem.HundredMark,
      SpeechSDK.PronunciationAssessmentGranularity.Word, false);
    pa.enableProsodyAssessment = true;
    pa.applyTo(recognizer);

    recognizer.recognizeOnceAsync(result => {
      recognizer.close();
      if (result.reason !== SpeechSDK.ResultReason.RecognizedSpeech) return resolve(null);
      const r = SpeechSDK.PronunciationAssessmentResult.fromResult(result);
      resolve({
        text: result.text,
        scores: {
          accuracy: r.accuracyScore, fluency: r.fluencyScore, prosody: r.prosodyScore,
          weakWords: (r.detailResult?.Words ?? [])
            .filter(w => w.PronunciationAssessment.AccuracyScore < 70)
            .map(w => w.Word)
        }
      });
    }, err => { recognizer.close(); reject(new Error(err)); });
  });
}

function showScores(s) {
  if (!s) return;
  const div = document.createElement('div');
  div.className = 'scores';
  const weak = s.weakWords.length ? ` · <span class="bad">Check: ${s.weakWords.join(', ')}</span>` : '';
  div.innerHTML = `Accuracy ${Math.round(s.accuracy)} · Fluency ${Math.round(s.fluency)}` +
    (s.prosody ? ` · Intonation ${Math.round(s.prosody)}` : '') + weak;
  chatEl.appendChild(div);
}

// Browser fallback: listen once; resolves with the recognized text.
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

// Ask the server for grammar/vocabulary feedback and show it under the user's message.
// Runs in parallel with the chat reply, so it never slows the conversation.
async function loadFeedback(text, context) {
  try {
    const res = await fetch('/feedback', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ text, context })
    });
    if (res.status !== 200) return; // 204 = no feedback available
    const fb = await res.json();
    log('Feedback:', fb);

    const card = document.createElement('div');
    card.className = 'feedback';
    if (fb.isCorrect) {
      card.innerHTML = '✅ Well said!' + (fb.better && fb.better !== text ? `<br>💡 More professional: <b>${escapeHtml(fb.better)}</b>` : '');
    } else {
      card.innerHTML = `✏️ Say: <b>${escapeHtml(fb.corrected)}</b>` +
        fb.issues.map(i => `<br>• ${escapeHtml(i)}`).join('') +
        (fb.better ? `<br>💡 More professional: <b>${escapeHtml(fb.better)}</b>` : '');
    }
    chatEl.appendChild(card);
    chatEl.scrollTop = chatEl.scrollHeight;
  } catch (e) { console.warn('[EnglishCoach] Feedback failed', e); }
}

// Prevent model text from being interpreted as HTML.
function escapeHtml(t) {
  return String(t).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
}

// One full conversation turn.
async function takeTurn() {
  micBtn.disabled = true;
  micBtn.classList.add('listening');
  statusEl.textContent = 'Listening...';
  try {
    let heard, scores = null;
    if (azure) { const r = await listenAzure(); heard = r?.text; scores = r?.scores; }
    else { heard = await listen(); }
    micBtn.classList.remove('listening');
    if (!heard) { statusEl.textContent = "I didn't hear anything. Try again."; return; }
    log('Heard:', heard);

    addMessage('user', heard);
    showScores(scores);
    if (scores) log('Pronunciation scores:', scores);
    history.push({ role: 'user', content: heard });

    // Fire feedback request now (not awaited) using the coach's last line as context.
    const lastCoachLine = [...history].reverse().find(m => m.role === 'assistant')?.content;
    loadFeedback(heard, lastCoachLine);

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

init();
