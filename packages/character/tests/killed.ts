import { stage, theShop, until } from './stage.ts'

const { characters } = stage(process.argv[2]!, {
  async anthropic({ colleagues: [kai] }, hands) {
    hands.session('native-1')
    await hands.ask(kai!.id, 'Is 12 right?')
    await hands.raise({ text: 'Send the notice?', options: [{ id: 'yes', label: 'Send' }, { id: 'no', label: 'Do not' }], key: 'send' })
    return { text: 'never said here' }
  },
  openai: () => ({ text: '12 is right.' }),
})
const { shop } = theShop(characters)
characters.say(characters.openRoom({ project: shop }), 'Announce the new price.', [])
const room = characters.kernel.find({ is: 'room' })[0]!.id
characters.say(room, 'Wren, go ahead.', [characters.kernel.find({ is: 'seat', room })[0]!.id])
await until(() => characters.waiting().length > 0)
process.stdout.write('waiting')
setInterval(() => {}, 1000)
