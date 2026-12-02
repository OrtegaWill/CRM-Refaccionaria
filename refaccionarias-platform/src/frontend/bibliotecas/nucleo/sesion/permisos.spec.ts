import { moduloAdmitido } from './permisos';

describe('moduloAdmitido (IT-029 C4; BR-SYN-003)', () => {
  it('solo los módulos de la lista; «*» admite todos; CORE y SYN siempre', () => {
    expect(moduloAdmitido(['cat', 'ter'], 'cat')).toBe(true);
    expect(moduloAdmitido(['cat', 'ter'], 'ven')).toBe(false);
    expect(moduloAdmitido(['*'], 'ven')).toBe(true);
    expect(moduloAdmitido([], 'core')).toBe(true);
    expect(moduloAdmitido([], 'syn')).toBe(true);
    expect(moduloAdmitido([], 'cat')).toBe(false);
  });

  it('acepta el prefijo de permiso con punto y no distingue mayúsculas', () => {
    expect(moduloAdmitido(['cat'], 'cat.')).toBe(true);
    expect(moduloAdmitido(['cat'], 'CAT')).toBe(true);
  });
});
