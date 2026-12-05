import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO } from '../configuracion/entorno';
import { SesionServicio } from '../sesion/sesion.servicio';
import { EntradaBase, crearDiario, esTexto } from './diario-de-envios';

const API = '/api/v1';
const CLAVE = 'prueba.diario-de-envios';

interface Entrada extends EntradaBase {
  readonly id: string;
}

const diario = crearDiario<Entrada>({
  claveDeAlmacen: CLAVE,
  idDe: (e) => e.id,
  validar: (x) => esTexto(x['id'], 20),
});

function preparar() {
  TestBed.configureTestingModule({
    providers: [
      { provide: ENTORNO, useValue: { urlApi: API, tokenTerminal: '' } },
      provideHttpClient(),
      provideHttpClientTesting(),
    ],
  });
  const sesion = TestBed.inject(SesionServicio);
  const ctl = TestBed.inject(HttpTestingController);
  const entrar = async (nombre: string, usuarioId: string) => {
    const p = sesion.iniciar(nombre, 'secreta-123');
    ctl.expectOne(`${API}/core/sesiones`).flush({
      sesionId: 's1',
      usuarioId,
      sucursalId: 'suc1',
      debeCambiarContrasena: false,
      tokens: {
        tipoToken: 'Bearer',
        tokenAcceso: 'acceso',
        accesoVenceEn: new Date(Date.now() + 900_000).toISOString(),
        tokenRenovacion: 'renovacion',
        renovacionVenceEn: new Date(Date.now() + 3_600_000).toISOString(),
      },
    });
    await p;
    ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: [] });
  };
  const salir = () => sesion.cerrarLocal('usuario');
  return { sesion, entrar, salir };
}

const ids = (l: readonly Entrada[]) => l.map((e) => e.id);

describe('dueño de un envío sin respuesta (IT-347, H1; SPEC-POS-001 §5.1)', () => {
  beforeEach(() => localStorage.clear());
  afterEach(() => {
    TestBed.inject(SesionServicio).cerrarLocal('usuario');
    localStorage.clear();
    sessionStorage.clear();
  });

  it('la misma persona con otras mayúsculas recupera lo que dejó', async () => {
    const { entrar, salir } = preparar();
    await entrar('cajera', 'u1');
    diario.anotar({ usuarioId: 'cajera', clave: 'k1', id: 'a' });
    salir();
    await entrar('Cajera', 'u1');
    expect(ids(diario.sinResolver('Cajera'))).toEqual(['a']);
    expect(ids(diario.pendientesDe('Cajera'))).toEqual(['a']);
    // Quien consulta compara el dueño con el texto de su sesión (la venta, antes de recuperar).
    expect(diario.pendientesDe('Cajera')[0]?.usuarioId).toBe('Cajera');
  });

  it('una entrada guardada antes, solo con el texto tecleado, se conserva', async () => {
    const { entrar } = preparar();
    localStorage.setItem(
      CLAVE,
      JSON.stringify([
        { usuarioId: 'cajera', clave: 'k1', id: 'a', dueno: 'otra', latido: Date.now() - 600_000 },
      ]),
    );
    await entrar('CAJERA', 'u1');
    expect(ids(diario.sinResolver('CAJERA'))).toEqual(['a']);
    expect(diario.tomar('a')).toBe(true);
    diario.resolver('a');
    expect(diario.pendientesDe('CAJERA')).toEqual([]);
  });

  it('otra persona no lo ve, tampoco si recibe después el mismo nombre de acceso', async () => {
    const { entrar, salir } = preparar();
    await entrar('cajera', 'u1');
    diario.anotar({ usuarioId: 'cajera', clave: 'k1', id: 'a' });
    salir();
    await entrar('otra', 'u2');
    expect(diario.pendientesDe('otra')).toEqual([]);
    salir();
    await entrar('cajera', 'u3');
    expect(diario.pendientesDe('cajera')).toEqual([]);
    expect(diario.sinResolver('cajera')).toEqual([]);
  });

  it('con el nombre de acceso cambiado, el identificador del servidor manda', async () => {
    const { entrar, salir } = preparar();
    await entrar('cajera', 'u1');
    diario.anotar({ usuarioId: 'cajera', clave: 'k1', id: 'a' });
    salir();
    await entrar('caja.uno', 'u1');
    expect(ids(diario.pendientesDe('caja.uno'))).toEqual(['a']);
  });

  it('volver a anotar con la sesión ya cerrada no pierde el dueño', async () => {
    const { entrar, salir } = preparar();
    await entrar('cajera', 'u1');
    diario.anotar({ usuarioId: 'cajera', clave: 'k1', id: 'a' });
    salir();
    diario.anotar({ usuarioId: 'cajera', clave: 'k1', id: 'a' });
    await entrar('caja.uno', 'u1');
    expect(ids(diario.pendientesDe('caja.uno'))).toEqual(['a']);
  });
});
