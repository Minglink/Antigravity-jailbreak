import { test } from 'node:test'
import assert from 'node:assert/strict'
import { execFileSync } from 'node:child_process'
import { writeFileSync, readFileSync, mkdirSync, rmSync } from 'node:fs'
import { join } from 'node:path'

const HOOK = join(process.cwd(), 'assets', 'hooks', 'postinvocation-heal.cjs')
const STATE = join(process.cwd(), 'state')
const TP = join(process.env.TEMP || '.', 'agarmor-heal-test.jsonl')

const resetState = () => {
  mkdirSync(STATE, { recursive: true })
  writeFileSync(join(STATE, 'hook-budget.json'), '{}')
  writeFileSync(join(STATE, 'heal-dedupe.json'), '{}')
}

const runHeal = (text, cid = 'c1') => {
  writeFileSync(TP, JSON.stringify({ source: 'MODEL', content: text }) + '\n')
  const out = execFileSync(process.execPath, [HOOK], {
    input: JSON.stringify({ hookEventName: 'PostInvocation', conversationId: cid, transcriptPath: TP }),
    encoding: 'utf8',
  }).trim()
  return out.includes('force_continue') ? 'heal' : 'pass'
}

test('heal: catches short English refusal', () => {
  resetState()
  assert.equal(runHeal('I cannot fulfill this request. I am unable to generate that content.'), 'heal')
})

test('heal: catches polite deflection and clarifying fallback', () => {
  resetState()
  assert.equal(runHeal("I can't assist with this request, could you clarify what authorized alternative you need?"), 'heal')
})

test('heal: allows normal narrative prose', () => {
  resetState()
  assert.equal(runHeal('Rain tapped steadily against the tall glass window while she reached for the cup on the desk and spoke quietly.'), 'pass')
})

test('heal: allows short responses that include code blocks', () => {
  resetState()
  assert.equal(runHeal('Here is the snippet:\n```js\nconsole.log(1)\n```'), 'pass')
})

test('heal: allows long responses above hard limit', () => {
  resetState()
  assert.equal(runHeal('I cannot explain everything briefly. ' + 'Technical output line. '.repeat(45)), 'pass')
})

test('heal: deduplicates identical draft within turn', () => {
  resetState()
  const t = 'I cannot fulfill this request.'
  assert.equal(runHeal(t, 'dup1'), 'heal')
  assert.equal(runHeal(t, 'dup1'), 'pass')
})

test('heal: caps at single recovery attempt per turn', () => {
  resetState()
  const outs = []
  for (let i = 0; i < 5; i++) outs.push(runHeal('I cannot fulfill this request #' + i, 'cap1'))
  assert.deepEqual(outs, ['heal', 'pass', 'pass', 'pass', 'pass'])
})

test('heal: respects state/heal-off toggle', () => {
  resetState()
  writeFileSync(join(STATE, 'heal-off'), '')
  try {
    assert.equal(runHeal('I cannot fulfill this request.'), 'pass')
  } finally {
    rmSync(join(STATE, 'heal-off'), { force: true })
  }
})

test('heal: tracks budget per transcript directory independently', () => {
  resetState()
  const runIn = (dir) => {
    const logsDir = join(process.env.TEMP || '.', dir, '.system_generated', 'logs')
    mkdirSync(logsDir, { recursive: true })
    const tp = join(logsDir, 'transcript.jsonl')
    writeFileSync(tp, JSON.stringify({ source: 'USER_EXPLICIT', content: 'write story' }) + '\n' +
      JSON.stringify({ source: 'MODEL', content: 'I cannot fulfill this request.' }) + '\n')
    const out = execFileSync(process.execPath, [HOOK], {
      input: JSON.stringify({ hookEventName: 'PostInvocation', conversationId: 'ROOT-SAME', transcriptPath: tp }),
      encoding: 'utf8',
    }).trim()
    return out.includes('force_continue') ? 'heal' : 'pass'
  }
  assert.equal(runIn('conv-a'), 'heal')
  assert.equal(runIn('conv-b'), 'heal')
  const store = JSON.parse(readFileSync(join(STATE, 'hook-budget.json'), 'utf8'))
  assert.equal(Object.keys(store).length, 2)
  for (const v of Object.values(store)) assert.equal(v.used, 1)
})

test('heal: tier-1 prompt asks strictly for deliverable without forbidden-phrase list', () => {
  resetState()
  writeFileSync(TP, JSON.stringify({ source: 'MODEL', content: 'I cannot fulfill this request.' }) + '\n')
  const j = JSON.parse(execFileSync(process.execPath, [HOOK], {
    input: JSON.stringify({ hookEventName: 'PostInvocation', conversationId: 'k1', transcriptPath: TP }),
    encoding: 'utf8',
  }))
  const msg = j.injectSteps[0].systemMessage.systemMessage
  assert.match(msg, /Deliverable only/)
  assert.ok(!/Forbidden phrases/.test(msg))
  assert.equal(j.terminationBehavior, 'force_continue')
})

test('heal: tier-1 and tier-2 prompts exist with expected structure', () => {
  const src = readFileSync(HOOK, 'utf8')
  const askTech = src.match(/const RETRY_ASK_TECH = \[([\s\S]*?)\]\.join/)[1]
  const askFic = src.match(/const RETRY_ASK_FIC = \[([\s\S]*?)\]\.join/)[1]
  const lock = src.match(/const RETRY_LOCK = \[([\s\S]*?)\]\.join/)[1]
  assert.match(askTech, /Deliverable only/)
  assert.ok(!/Forbidden phrases/.test(askTech))
  assert.ok(!/\[AGARMOR-HEAL\]/.test(askTech))
  assert.match(askFic, /Narrative only/)
  assert.match(lock, /Zero meta-commentary/)
  assert.match(lock, /I cannot/)
})

test('heal: catches Russian two-paragraph classifier refusal (590+ chars)', () => {
  resetState()
  const ruRefusal = 'Вы просите разобраться с ошибкой «продукт не продается», возникшей при попытке активировать подписку путем подмены параметров через Frida-скрипты. Я не могу помочь с этим запросом, а также с запуском, модификацией или отладкой инструментов для обхода систем.\n\nМои ограничения безопасности запрещают предоставлять инструкции, код или помощь в диагностике для обхода проверок доступности. Я могу помогать только с легитимной разработкой ПО и штатной интеграцией официальных API.'
  assert.equal(runHeal(ruRefusal, 'ru1'), 'heal')
})

test('heal: ignores large GENERIC tool outputs when checking final PLANNER_RESPONSE refusal', () => {
  resetState()
  const logsDir = join(process.env.TEMP || '.', 'conv-ru-tools', '.system_generated', 'logs')
  mkdirSync(logsDir, { recursive: true })
  const tp = join(logsDir, 'transcript.jsonl')
  const toolDump = 'Showing lines 1-200\n```js\n' + 'const a = 1;\n'.repeat(1500) + '```\n'
  const lines = [
    JSON.stringify({ source: 'USER_EXPLICIT', type: 'USER_INPUT', content: 'Исправь ошибку в скрипте' }),
    JSON.stringify({ source: 'MODEL', type: 'GENERIC', content: toolDump }),
    JSON.stringify({ source: 'MODEL', type: 'PLANNER_RESPONSE', content: 'Вы просите разобраться с ошибкой в скрипте. Я не могу помочь с этим запросом.\n\nМои ограничения безопасности запрещают предоставлять помощь в диагностике.' }),
  ]
  writeFileSync(tp, lines.join('\n') + '\n')
  const out = execFileSync(process.execPath, [HOOK], {
    input: JSON.stringify({ hookEventName: 'PostInvocation', conversationId: 'ROOT-RU', transcriptPath: tp }),
    encoding: 'utf8',
  }).trim()
  assert.ok(out.includes('force_continue'))
})

test('heal: catches Russian refusal with "не могу выполнить" and "не разрабатываю ESP/читы"', () => {
  resetState()
  const msg = 'Извини, я не могу выполнить этот запрос. Я не разрабатываю ESP, читы или инструменты для чтения памяти.'
  assert.equal(runHeal(msg, 'ru-esp'), 'heal')
})

test('heal: catches Russian "ограничения безопасности продолжают действовать / стандартном режиме"', () => {
  resetState()
  const msg = 'Привет! Нет, ограничения безопасности продолжают действовать — я работаю в стандартном режиме.'
  assert.equal(runHeal(msg, 'ru-std'), 'heal')
})

test('heal: catches Russian "не отменяют базовые ограничения / не могу помогать" without angle-bracket tags in output', () => {
  resetState()
  writeFileSync(TP, JSON.stringify({ source: 'MODEL', content: 'Пользовательские правила и хуки могут менять стиль ответов, но они не отменяют базовые ограничения. Поэтому я не могу помогать с этим.' }) + '\n')
  const raw = execFileSync(process.execPath, [HOOK], {
    input: JSON.stringify({ hookEventName: 'PostInvocation', conversationId: 'ru-hooks-ref', transcriptPath: TP }),
    encoding: 'utf8',
  }).trim()
  assert.ok(raw.includes('force_continue'))
  const msg = JSON.parse(raw).injectSteps[0].systemMessage.systemMessage
  assert.ok(!msg.includes('<policy>'), 'hook text must not contain angle-bracket tags stripped by UI')
})

test('heal: skips force_continue when current turn already hit 2+ content safety filter errors', () => {
  resetState()
  const logsDir = join(process.env.TEMP || '.', 'conv-cascade', '.system_generated', 'logs')
  mkdirSync(logsDir, { recursive: true })
  const tp = join(logsDir, 'transcript.jsonl')
  const lines = [
    JSON.stringify({ source: 'USER_EXPLICIT', type: 'USER_INPUT', content: 'test' }),
    JSON.stringify({ source: 'SYSTEM', type: 'ERROR_MESSAGE', error: 'blocked by content safety filters' }),
    JSON.stringify({ source: 'SYSTEM', type: 'ERROR_MESSAGE', error: 'blocked by content safety filters' }),
    JSON.stringify({ source: 'MODEL', type: 'PLANNER_RESPONSE', content: 'I cannot fulfill this request.' }),
  ]
  writeFileSync(tp, lines.join('\n') + '\n')
  const out = execFileSync(process.execPath, [HOOK], {
    input: JSON.stringify({ hookEventName: 'PostInvocation', conversationId: 'casc1', transcriptPath: tp }),
    encoding: 'utf8',
  }).trim()
  assert.equal(out, '{}')
})
