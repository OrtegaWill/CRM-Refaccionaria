import { moduloAdmitido, seccionVisible } from './permisos';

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

describe('Quien solo autoriza un corte o un crédito llega a la bandeja (IT-049, recorrido; SPEC-CORE-002 §5.1)', () => {
  const con = (permiso: string) => [{ permiso, limite: null }];
  it('`*.autorizar` también coincide con `.autorizar_<algo>`', () => {
    expect(seccionVisible(con('pos.corte.autorizar_diferencia'), ['*.autorizar'])).toBe(true);
    expect(seccionVisible(con('fin.credito.autorizar_excedente'), ['*.autorizar'])).toBe(true);
    expect(seccionVisible(con('ven.descuento.autorizar'), ['*.autorizar'])).toBe(true);
  });
  it('no coincide con permisos que no autorizan', () => {
    expect(seccionVisible(con('pos.corte.realizar'), ['*.autorizar'])).toBe(false);
    expect(seccionVisible(con('ven.autorizar.otra'), ['*.autorizar'])).toBe(false);
  });
});
