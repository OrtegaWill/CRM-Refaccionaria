import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { NotificacionServicio } from '@ui';
import { ENTORNO, Entorno } from '../configuracion/entorno';
import { interceptorSesion } from '../sesion/sesion.interceptor';
import { ALMACEN_IDENTIDAD, AlmacenIdentidad, IdentidadPc } from './almacen-identidad';
import { deBase64Url, exportarPublica, generarPar } from './claves';
import {
  DispositivoServicio,
  MENSAJE_ACTIVACION_NO_VALIDA,
  MENSAJE_SIN_ALMACEN,
  MENSAJE_SIN_CONTEXTO_SEGURO,
  describirEquipo,
} from './dispositivo.servicio';

const API = '/api/v1';

class AlmacenEnMemoria implements AlmacenIdentidad {
  valor: IdentidadPc | null = null;
  falla = false;
  guardados = 0;
  leer = async () => {
    if (this.falla) throw new Error('no disponible');
    return this.valor;
  };
  guardar = async (i: IdentidadPc) => {
    if (this.falla) throw new Error('no disponible');
    this.guardados++;
    this.valor = i;
  };
  borrar = async () => {
    this.valor = null;
  };
}

function preparar(banderas: Entorno['banderas'] | null = { pcConParDeClaves: true }) {
  const almacen = new AlmacenEnMemoria();
  TestBed.configureTestingModule({
    providers: [
      {
        provide: ENTORNO,
        useValue: { urlApi: API, tokenTerminal: null, banderas: banderas ?? undefined },
      },
      { provide: ALMACEN_IDENTIDAD, useValue: almacen },
      { provide: NotificacionServicio, useValue: { mostrar: () => undefined } },
      provideHttpClient(withInterceptors([interceptorSesion])),
      provideHttpClientTesting(),
    ],
  });
  return {
    almacen,
    servicio: TestBed.inject(DispositivoServicio),
    ctl: TestBed.inject(HttpTestingController),
  };
}

/** Espera a que la petición exista: generar el par de claves es asíncrono y toma unos milisegundos. */
async function peticion(ctl: HttpTestingController, url: string) {
  for (let i = 0; i < 400; i++) {
    const m = ctl.match(url);
    if (m.length) return m[0];
    await new Promise<void>((r) => setTimeout(r, 5));
  }
  throw new Error(`No llegó la petición ${url}`);
}

describe('DispositivoServicio (IT-017, SPEC-SYN-001 §5 y §6)', () => {
  beforeEach(() => {
    vi.stubGlobal('isSecureContext', true);
    vi.stubGlobal('indexedDB', {});
  });
  afterEach(() => vi.unstubAllGlobals());

  describe('criterio 9: con la bandera apagada no hace nada', () => {
    it('no lee el almacén, no pide activación y no tiene identidad', async () => {
      const { servicio, almacen } = preparar({ pcConParDeClaves: false });
      almacen.valor = {
        dispositivoId: 'x',
        par: await generarPar(),
        sucursal: { id: '1', codigo: 'A', nombre: 'A' },
        tipo: 'caja',
      };
      await servicio.cargar();
      expect(servicio.habilitado).toBe(false);
      expect(servicio.estado()).toBe('apagado');
      expect(servicio.requiereActivacion()).toBe(false);
      expect(servicio.dispositivoId()).toBeNull();
    });
    it('sin banderas tampoco', async () => {
      const { servicio } = preparar(null);
      await servicio.cargar();
      expect(servicio.estado()).toBe('apagado');
    });
  });

  describe('arranque', () => {
    it('sin identidad guardada pide la activación', async () => {
      const { servicio } = preparar();
      expect(servicio.estado()).toBe('cargando');
      await servicio.cargar();
      expect(servicio.requiereActivacion()).toBe(true);
    });

    it('con identidad guardada queda activada y expone solo el id, la sucursal y el tipo', async () => {
      const { servicio, almacen } = preparar();
      almacen.valor = {
        dispositivoId: 'pc-9',
        par: await generarPar(),
        sucursal: { id: 's1', codigo: 'MAT', nombre: 'Matriz' },
        tipo: 'mostrador',
      };
      await servicio.cargar();
      expect(servicio.estado()).toBe('activada');
      expect(servicio.dispositivoId()).toBe('pc-9');
      expect(servicio.sucursal()?.codigo).toBe('MAT');
      expect(servicio.tipo()).toBe('mostrador');
    });

    it('si el almacén no se puede leer, pide la activación', async () => {
      const { servicio, almacen } = preparar();
      almacen.falla = true;
      await servicio.cargar();
      expect(servicio.requiereActivacion()).toBe(true);
    });
  });

  describe('activación (criterio 4)', () => {
    it('AC-SYN-01: POST /syn/activacion lleva código, clavePublica {kty,crv,x,y} y descripcion; guarda la identidad con la privada no extraíble', async () => {
      const { servicio, almacen, ctl } = preparar();
      await servicio.cargar();
      const p = servicio.activar('12345678', '  Caja 2  ');
      const r = await peticion(ctl, `${API}/syn/activacion`);
      expect(r.request.method).toBe('POST');
      const cuerpo = r.request.body as {
        codigo: string;
        clavePublica: Record<string, string>;
        descripcion: { nombre?: string; navegador: string; sistema: string };
      };
      expect(Object.keys(cuerpo).sort()).toEqual(['clavePublica', 'codigo', 'descripcion']);
      expect(cuerpo.codigo).toBe('12345678');
      expect(Object.keys(cuerpo.clavePublica).sort()).toEqual(['crv', 'kty', 'x', 'y']);
      expect(cuerpo.clavePublica['kty']).toBe('EC');
      expect(cuerpo.clavePublica['crv']).toBe('P-256');
      expect(cuerpo.descripcion.nombre).toBe('Caja 2');
      expect(cuerpo.descripcion.navegador.length).toBeGreaterThan(0);
      expect(cuerpo.descripcion.sistema.length).toBeGreaterThan(0);
      expect(r.request.headers.has('Authorization')).toBe(false);
      expect(r.request.headers.has('X-Dispositivo')).toBe(false);
      r.flush(
        {
          dispositivoId: 'pc-1',
          sucursal: { id: 's1', codigo: 'MAT', nombre: 'Matriz' },
          tipo: 'caja',
        },
        { status: 201, statusText: 'Created' },
      );
      expect(await p).toEqual({ correcto: true });
      expect(servicio.estado()).toBe('activada');
      expect(servicio.dispositivoId()).toBe('pc-1');
      expect(almacen.valor?.par.privateKey.extractable).toBe(false);
      // La pública que se guardó es la que viajó.
      expect(await exportarPublica(almacen.valor!.par)).toEqual(cuerpo.clavePublica);
    });

    it('sin nombre descriptivo no manda `nombre`', async () => {
      const { servicio, ctl } = preparar();
      await servicio.cargar();
      const p = servicio.activar('12345678', '   ');
      const r = await peticion(ctl, `${API}/syn/activacion`);
      expect('nombre' in (r.request.body as { descripcion: object }).descripcion).toBe(false);
      r.flush({
        dispositivoId: 'pc-1',
        sucursal: { id: 's', codigo: 'c', nombre: 'n' },
        tipo: 'caja',
      });
      await p;
    });

    it('BR-SYN-001: el 422 da el mismo mensaje para cualquier causa y no guarda nada', async () => {
      const { servicio, almacen, ctl } = preparar();
      await servicio.cargar();
      for (const codigo of ['syn.activacion.no_valida', 'otro', undefined]) {
        const p = servicio.activar('00000000');
        (await peticion(ctl, `${API}/syn/activacion`)).flush(
          { codigo },
          { status: 422, statusText: 'Unprocessable Entity' },
        );
        const r = await p;
        expect(r).toEqual({
          correcto: false,
          fallo: 'codigo',
          mensaje: MENSAJE_ACTIVACION_NO_VALIDA,
        });
      }
      expect(almacen.valor).toBeNull();
      expect(servicio.requiereActivacion()).toBe(true);
    });

    it('sin red y falla del servidor dan sus propios mensajes', async () => {
      const { servicio, ctl } = preparar();
      await servicio.cargar();
      let p = servicio.activar('12345678');
      (await peticion(ctl, `${API}/syn/activacion`)).error(new ProgressEvent('error'), {
        status: 0,
      });
      expect((await p).correcto).toBe(false);
      expect(await p).toMatchObject({ fallo: 'sin-red' });
      p = servicio.activar('12345678');
      (await peticion(ctl, `${API}/syn/activacion`)).flush(
        {},
        { status: 500, statusText: 'Error' },
      );
      expect(await p).toMatchObject({ fallo: 'servidor' });
    });

    it('SPEC-SYN-001 §9: sin contexto seguro no intenta activar (ninguna petición)', async () => {
      vi.stubGlobal('isSecureContext', false);
      const { servicio, ctl } = preparar();
      await servicio.cargar();
      const r = await servicio.activar('12345678');
      expect(r).toEqual({
        correcto: false,
        fallo: 'contexto',
        mensaje: MENSAJE_SIN_CONTEXTO_SEGURO,
      });
      ctl.expectNone(`${API}/syn/activacion`);
    });

    it('sin IndexedDB no intenta activar y lo explica', async () => {
      vi.stubGlobal('indexedDB', undefined);
      const { servicio, ctl } = preparar();
      await servicio.cargar();
      const r = await servicio.activar('12345678');
      expect(r).toEqual({ correcto: false, fallo: 'almacen', mensaje: MENSAJE_SIN_ALMACEN });
      ctl.expectNone(`${API}/syn/activacion`);
    });

    it('si el servidor aceptó pero no se pudo guardar, no queda como activada y lo dice', async () => {
      const { servicio, almacen, ctl } = preparar();
      await servicio.cargar();
      almacen.falla = true;
      const p = servicio.activar('12345678');
      (await peticion(ctl, `${API}/syn/activacion`)).flush({
        dispositivoId: 'pc-1',
        sucursal: { id: 's', codigo: 'c', nombre: 'n' },
        tipo: 'caja',
      });
      expect(await p).toMatchObject({ correcto: false, fallo: 'almacen' });
      expect(servicio.estado()).toBe('sin-identidad');
    });
  });

  describe('prueba de posesión (criterios 3 y 4)', () => {
    async function activada() {
      const c = preparar();
      const par = await generarPar();
      c.almacen.valor = {
        dispositivoId: 'pc-1',
        par,
        sucursal: { id: 's1', codigo: 'MAT', nombre: 'Matriz' },
        tipo: 'caja',
      };
      await c.servicio.cargar();
      return { ...c, par };
    }

    it('AC-SYN-01: pide POST /syn/desafios {dispositivoId}, firma el desafío y devuelve {id, desafio, firma} verificable', async () => {
      const { servicio, ctl, par } = await activada();
      const p = servicio.probarPosesion();
      const r = ctl.expectOne(`${API}/syn/desafios`);
      expect(r.request.method).toBe('POST');
      expect(r.request.body).toEqual({ dispositivoId: 'pc-1' });
      expect(r.request.headers.get('X-Dispositivo')).toBe('pc-1');
      expect(r.request.headers.has('Authorization')).toBe(false);
      const desafio = btoa('x'.repeat(32)).replace(/=+$/, '');
      r.flush({ desafio, venceEn: new Date(Date.now() + 60_000).toISOString() });
      const prueba = await p;
      expect(prueba.ok).toBe(true);
      if (!prueba.ok) return;
      expect(Object.keys(prueba.dispositivo).sort()).toEqual(['desafio', 'firma', 'id']);
      expect(prueba.dispositivo.id).toBe('pc-1');
      expect(prueba.dispositivo.desafio).toBe(desafio);
      const publica = await crypto.subtle.importKey(
        'jwk',
        await exportarPublica(par),
        { name: 'ECDSA', namedCurve: 'P-256' },
        false,
        ['verify'],
      );
      const valida = await crypto.subtle.verify(
        { name: 'ECDSA', hash: 'SHA-256' },
        publica,
        deBase64Url(prueba.dispositivo.firma),
        new TextEncoder().encode(desafio),
      );
      expect(valida).toBe(true);
    });

    it('un desafío por intento: dos pruebas, dos peticiones', async () => {
      const { servicio, ctl } = await activada();
      const a = servicio.probarPosesion();
      ctl.expectOne(`${API}/syn/desafios`).flush({ desafio: 'AAAA', venceEn: 'x' });
      await a;
      const b = servicio.probarPosesion();
      ctl.expectOne(`${API}/syn/desafios`).flush({ desafio: 'BBBB', venceEn: 'x' });
      await b;
    });

    it('BR-SYN-001: 403 es `terminal`; sin red y falla del servidor son otros fallos', async () => {
      const { servicio, ctl } = await activada();
      const casos: [number, string][] = [
        [403, 'terminal'],
        [0, 'sin-red'],
        [500, 'servidor'],
      ];
      for (const [status, fallo] of casos) {
        const p = servicio.probarPosesion();
        const r = ctl.expectOne(`${API}/syn/desafios`);
        if (status === 0) r.error(new ProgressEvent('error'), { status: 0 });
        else
          r.flush({ codigo: 'core.sesion.dispositivo_no_autorizado' }, { status, statusText: 'x' });
        expect(await p).toEqual({ ok: false, fallo });
      }
    });

    it('sin identidad no hay prueba (terminal)', async () => {
      const { servicio } = preparar();
      await servicio.cargar();
      expect(await servicio.probarPosesion()).toEqual({ ok: false, fallo: 'terminal' });
    });
  });

  it('olvidar borra la identidad y vuelve a pedir la activación', async () => {
    const { servicio, almacen } = preparar();
    almacen.valor = {
      dispositivoId: 'pc-1',
      par: await generarPar(),
      sucursal: { id: 's1', codigo: 'MAT', nombre: 'Matriz' },
      tipo: 'caja',
    };
    await servicio.cargar();
    await servicio.olvidar();
    expect(almacen.valor).toBeNull();
    expect(servicio.requiereActivacion()).toBe(true);
    expect(servicio.dispositivoId()).toBeNull();
  });

  it('si no se pudo borrar, la identidad sigue y no se finge el borrado', async () => {
    const { servicio, almacen } = preparar();
    almacen.valor = {
      dispositivoId: 'pc-1',
      par: await generarPar(),
      sucursal: { id: 's1', codigo: 'MAT', nombre: 'Matriz' },
      tipo: 'caja',
    };
    await servicio.cargar();
    almacen.borrar = async () => {
      throw new Error('no se pudo');
    };
    await servicio.olvidar();
    expect(servicio.estado()).toBe('activada');
  });

  describe('retirarIdentidadAnterior (IT-850, criterio 8)', () => {
    async function conIdentidad() {
      const c = preparar();
      c.almacen.valor = {
        dispositivoId: 'pc-1',
        par: await generarPar(),
        sucursal: { id: 's1', codigo: 'MAT', nombre: 'Matriz' },
        tipo: 'caja',
      };
      await c.servicio.cargar();
      return c;
    }

    it('borra la llave del método anterior sin pedir la activación y deja de dar el id de la PC', async () => {
      const { servicio, almacen } = await conIdentidad();
      expect(await servicio.retirarIdentidadAnterior()).toBe(true);
      expect(almacen.valor).toBeNull();
      expect(servicio.dispositivoId()).toBeNull();
      expect(servicio.requiereActivacion()).toBe(false);
      expect(await servicio.probarPosesion()).toEqual({ ok: false, fallo: 'terminal' });
    });

    it('si no se pudo borrar, no finge nada: la identidad sigue y al cargar otra vez se lee', async () => {
      const { servicio, almacen } = await conIdentidad();
      const borrar = almacen.borrar;
      almacen.borrar = async () => {
        throw new Error('no se pudo');
      };
      expect(await servicio.retirarIdentidadAnterior()).toBe(false);
      expect(servicio.dispositivoId()).toBe('pc-1');
      almacen.borrar = borrar;
      await servicio.cargar();
      expect(servicio.dispositivoId()).toBe('pc-1');
      expect(await servicio.retirarIdentidadAnterior()).toBe(true);
      expect(almacen.valor).toBeNull();
    });
  });

  describe('describirEquipo', () => {
    it('reconoce navegador y sistema de los más comunes', () => {
      expect(
        describirEquipo({
          userAgent:
            'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36 Edg/130.0.0.0',
        }),
      ).toEqual({ navegador: 'Edge 130', sistema: 'Windows' });
      expect(
        describirEquipo({
          userAgent: 'Mozilla/5.0 (X11; Linux x86_64; rv:130.0) Gecko/20100101 Firefox/130.0',
        }),
      ).toEqual({ navegador: 'Firefox 130', sistema: 'Linux' });
      expect(describirEquipo({ userAgent: '' })).toEqual({
        navegador: 'Navegador desconocido',
        sistema: 'Sistema desconocido',
      });
    });
  });
});
