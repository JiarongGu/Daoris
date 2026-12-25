import { openCharacters, type Memory, type RunTurn, type Turn } from '@daoris/character'

// 底子给的：一家智能体的连接。这里是假的，说的是 ACP 的样子。
interface Client {
  requestPermission(request: { toolCall: { toolCallId: string; title: string }; options: { optionId: string; name: string }[] }):
    Promise<{ outcome: 'selected'; optionId: string } | { outcome: 'cancelled' }>
  askColleague(name: string, text: string): Promise<string>
}
const agents: Record<string, (prompt: string, client: Client) => Promise<string>> = {
  async anthropic(_, client) {
    const view = await client.askColleague('Kai', '价格写 12 对吗？')
    const answer = await client.requestPermission({
      toolCall: { toolCallId: 'call-1', title: '发出 notice.md' },
      options: [{ optionId: 'allow', name: '发' }, { optionId: 'reject', name: '不发' }],
    })
    return `Kai 说「${view}」。${answer.outcome === 'selected' && answer.optionId === 'allow' ? '通知发出去了。' : '通知没发。'}`
  },
  openai: async prompt => prompt.includes('12') ? '对，和进货单一致。' : '你好。',
}

// 接进来要写的就是这一个函数：跑一轮，中途的问话交给 hands，最后的话返回。
const run: RunTurn = async (turn, hands) => {
  hands.session(turn.session ?? `${turn.maker}-${turn.seat}`)
  const text = await agents[turn.maker]!(promptOf(turn), {
    async askColleague(name, question) {
      const colleague = turn.colleagues.find(one => one.name === name)
      if (!colleague) throw new Error(`${name} 不在这里`)
      return (await hands.ask(colleague.id, question)).text ?? ''
    },
    async requestPermission({ toolCall, options }) {
      const { choice } = await hands.raise({
        text: toolCall.title, detail: toolCall, key: toolCall.toolCallId,
        options: options.map(({ optionId, name }) => ({ id: optionId, label: name })),
      })
      return choice === undefined ? { outcome: 'cancelled' } : { outcome: 'selected', optionId: choice }
    },
  })
  return { text }
}

function promptOf({ instructions, lines, question }: Turn): string {
  return [instructions, ...lines.map(({ from, text }) => `${from}: ${text}`), question && `${question.from} asks you: ${question.text}`].filter(Boolean).join('\n\n')
}

const kept: Parameters<Memory['keep']>[0][] = []
const memory: Memory = {
  keep: one => void kept.push(one),
  find: owner => kept.filter(one => JSON.stringify(one.owner) === JSON.stringify(owner)).map(({ text }) => text),
}

const characters = openCharacters({ file: ':memory:', run, memory })
const wren = characters.add('companion', { name: 'Wren', nature: '先听，再用几句平常话回答。' })
const kai = characters.add('companion', { name: 'Kai', nature: '数字没对上之前不信。' })
const writer = characters.add('role', { name: '写通知', work: '写店里发给客人的通知。', maker: 'anthropic' })
const checker = characters.add('role', { name: '核数', work: '核对数字。', maker: 'openai' })
const shop = characters.add('project', { name: '小店', companions: [{ companion: wren, role: writer }, { companion: kai, role: checker }] })
const room = characters.openRoom({ project: shop })

// 人的话进来。
const { id: wrenHere } = characters.kernel.find({ is: 'seat', room, companion: wren })[0]!
characters.say(room, '把新价格通知客人。', [wrenHere])

// 窗口是人这一位的读者：读到什么画什么，画完 commit。
for (;;) {
  const message = await characters.person.next()
  if (message.asks === undefined) {
    console.log((message.body as { text: string }).text)
    characters.person.commit()
    break
  }
  for (const { seq, name, text, options } of characters.waiting()) {
    console.log(`${name} 要问：${text}（${options?.map(({ label }) => label).join(' / ')}）`)
    characters.answer(seq, { choice: 'allow' })
  }
  characters.person.commit()
}
await characters.close()
