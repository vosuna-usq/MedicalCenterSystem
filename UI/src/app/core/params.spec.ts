import { toParams } from './params';

describe('toParams', () => {
  it('drops empty filters and keeps the rest', () => {
    const params = toParams({ locationId: '', specialtyId: 's1', doctorId: undefined, weekStart: null, page: 2 });
    expect(params.toString()).toBe('specialtyId=s1&page=2');
  });
});
