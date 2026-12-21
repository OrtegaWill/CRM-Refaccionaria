import {
  CLAVE_FORMATO_COMPROBANTE,
  guardarFormato,
  leerFormatoGuardado,
} from './preferencia-comprobante';

describe('Preferencia de formato del comprobante (DEC-294)', () => {
  beforeEach(() => localStorage.removeItem(CLAVE_FORMATO_COMPROBANTE));
  afterEach(() => localStorage.removeItem(CLAVE_FORMATO_COMPROBANTE));

  it('por defecto es 80 mm', () => {
    expect(leerFormatoGuardado()).toBe('80');
  });

  it('guarda y lee cada formato con la clave propia', () => {
    for (const f of ['carta', '58', '80'] as const) {
      guardarFormato(f);
      expect(localStorage.getItem('plataforma.comprobante.formato')).toBe(f);
      expect(leerFormatoGuardado()).toBe(f);
    }
  });

  it('un valor desconocido guardado se ignora', () => {
    localStorage.setItem('plataforma.comprobante.formato', 'a4');
    expect(leerFormatoGuardado()).toBe('80');
  });

  it('si el almacenamiento falla no se rompe', () => {
    const espia = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('lleno');
    });
    expect(() => guardarFormato('carta')).not.toThrow();
    espia.mockRestore();
    const lee = vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('bloqueado');
    });
    expect(leerFormatoGuardado()).toBe('80');
    lee.mockRestore();
  });
});
