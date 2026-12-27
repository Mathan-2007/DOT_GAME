import { payFor, scoreReward } from '../src/game/config.service';

describe('score rewards: ₹1 off the ₹99 shawarma per shawarma', () => {
  it('nothing for 0', () => expect(scoreReward(0, true)).toBeNull());
  it('1 shawarma = ₹1 off', () => expect(scoreReward(1, true)!.reward).toBe('₹1 off'));
  it('10 shawarmas = pay ₹89', () => {
    const r = scoreReward(10, true)!;
    expect(r.reward).toBe('₹10 off');
    expect(payFor('score', r.reward, r.free)).toBe(89);
  });
  it('53 shawarmas = pay ₹46', () => expect(payFor('score', scoreReward(53, true)!.reward, false)).toBe(46));
  it('98 shawarmas = pay ₹1', () => expect(scoreReward(98, true)!.reward).toBe('₹98 off'));
  it('99 or more = free shawarma', () => {
    expect(scoreReward(99, true)).toEqual({ reward: '1 free shawarma', free: true, off: 99 });
    expect(scoreReward(150, true)!.free).toBe(true);
    expect(payFor('score', '1 free shawarma', true)).toBe(0);
  });
  it('free limit reached today: ₹98 off instead', () => expect(scoreReward(120, false)).toEqual({ reward: '₹98 off', free: false, off: 98 }));
  it('weekly prizes have no price', () => expect(payFor('weekly', 'Any 1 item', false)).toBeNull());
});
