import { hoyEnZona } from './hoy-en-zona';

describe('hoyEnZona (IT-562)', () => {
  it('da el día de la zona, adelante o atrás de UTC', () => {
    expect(hoyEnZona('Pacific/Kiritimati', new Date('2026-03-10T10:30:00Z'))).toBe('2026-03-11');
    expect(hoyEnZona('Pacific/Pago_Pago', new Date('2026-03-10T05:00:00Z'))).toBe('2026-03-09');
  });

  it('sin zona o con una desconocida no inventa un día', () => {
    expect(hoyEnZona(undefined)).toBeNull();
    expect(hoyEnZona('')).toBeNull();
    expect(hoyEnZona('Zona/Inexistente')).toBeNull();
  });
});
