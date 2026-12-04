import { AlmacenLike, CandadosLike, crearPestana } from './pestana';

/** Una memoria de prueba. `copiar` hace lo que hace el navegador al duplicar una pestaña. */
class Memoria implements AlmacenLike {
  constructor(public datos = new Map<string, string>()) {}
  getItem = (k: string) => this.datos.get(k) ?? null;
  setItem = (k: string, v: string) => void this.datos.set(k, v);
  removeItem = (k: string) => void this.datos.delete(k);
  copiar = () => new Memoria(new Map(this.datos));
}

/** Web Locks de prueba: `soltar` es lo que pasa cuando la pestaña muere. */
class Candados implements CandadosLike {
  readonly sostenidos = new Set<string>();
  request(
    nombre: string,
    _o: { ifAvailable: true },
    cuando: (c: unknown) => Promise<unknown> | undefined,
  ) {
    if (this.sostenidos.has(nombre)) {
      cuando(null);
      return Promise.resolve();
    }
    this.sostenidos.add(nombre);
    cuando({ name: nombre });
    return new Promise<void>(() => undefined);
  }
  query = async () => ({ held: [...this.sostenidos].map((name) => ({ name })) });
  soltar = (nombre: string) => this.sostenidos.delete(nombre);
}

let n = 0;
const base = (extra: Partial<Parameters<typeof crearPestana>[0]> = {}) => ({
  sesion: new Memoria(),
  compartido: new Memoria(),
  candados: null,
  ahora: () => 1_800_000_000_000,
  nuevoId: () => `id-${++n}`,
  alDescargar: () => undefined,
  intervaloMs: 3_600_000,
  ...extra,
});

describe('Identidad de la pestaña (IT-033, revisión ciclo 2)', () => {
  describe('con Web Locks, la vida la dice el candado', () => {
    it('recargar la MISMA pestaña conserva el dueño', async () => {
      const candados = new Candados();
      const sesion = new Memoria();
      const antes = crearPestana(base({ sesion, candados }));
      await antes.lista;
      const dueno = antes.dueno();
      candados.soltar(`pos-pestana-${dueno}`); // la pestaña se recarga: el candado se suelta
      const despues = crearPestana(base({ sesion, candados }));
      await despues.lista;
      expect(despues.dueno()).toBe(dueno);
    });

    it('una pestaña DUPLICADA no hereda el dueño aunque el navegador copie la memoria de sesión', async () => {
      const candados = new Candados();
      const sesion = new Memoria();
      const original = crearPestana(base({ sesion, candados }));
      await original.lista;
      const copia = crearPestana(base({ sesion: sesion.copiar(), candados }));
      await copia.lista;
      expect(copia.dueno()).not.toBe(original.dueno());
      expect(original.dueno()).toBe(original.dueno());
      // Y cada una sostiene su propio candado.
      expect(candados.sostenidos.size).toBe(2);
    });

    it('vivaDe dice si la pestaña de un dueño sigue viva, sin mirar el reloj', async () => {
      const candados = new Candados();
      const a = crearPestana(base({ candados }));
      await a.lista;
      const b = crearPestana(base({ candados }));
      await b.lista;
      expect(await b.vivaDe(a.dueno())).toBe(true);
      candados.soltar(`pos-pestana-${a.dueno()}`);
      expect(await b.vivaDe(a.dueno())).toBe(false);
    });
  });

  describe('sin Web Locks, una marca de vida', () => {
    it('recargar conserva el dueño porque al descargarse la pestaña borra su marca', async () => {
      const sesion = new Memoria();
      const compartido = new Memoria();
      let alDescargar: () => void = () => undefined;
      const antes = crearPestana(
        base({ sesion, compartido, alDescargar: (f) => (alDescargar = f) }),
      );
      await antes.lista;
      alDescargar(); // pagehide
      const despues = crearPestana(base({ sesion, compartido }));
      await despues.lista;
      expect(despues.dueno()).toBe(antes.dueno());
    });

    it('una duplicada, con la marca de la original fresca, toma otro dueño', async () => {
      const sesion = new Memoria();
      const compartido = new Memoria();
      const original = crearPestana(base({ sesion, compartido }));
      await original.lista;
      const copia = crearPestana(base({ sesion: sesion.copiar(), compartido }));
      await copia.lista;
      expect(copia.dueno()).not.toBe(original.dueno());
    });

    it('si la original murió sin despedirse (marca vieja), se reutiliza', async () => {
      const sesion = new Memoria();
      const compartido = new Memoria();
      let reloj = 1_800_000_000_000;
      const original = crearPestana(base({ sesion, compartido, ahora: () => reloj }));
      await original.lista;
      reloj += 300_000;
      const despues = crearPestana(base({ sesion, compartido, ahora: () => reloj }));
      await despues.lista;
      expect(despues.dueno()).toBe(original.dueno());
    });

    it('sin forma de saberlo, vivaDe dice null (decide el reloj del latido)', async () => {
      const p = crearPestana(base());
      await p.lista;
      expect(await p.vivaDe('otro')).toBeNull();
    });
  });

  describe('sin Web Locks y con el almacenamiento lleno (IT-109)', () => {
    class Llena implements AlmacenLike {
      lleno = false;
      private readonly datos = new Map<string, string>();
      getItem(k: string) {
        return this.datos.get(k) ?? null;
      }
      setItem(k: string, v: string) {
        if (this.lleno) throw new Error('QuotaExceededError');
        this.datos.set(k, v);
      }
      removeItem(k: string) {
        this.datos.delete(k);
      }
    }

    afterEach(() => vi.useRealTimers());

    it('IT-109: un refresco de la marca que falla no lanza, y al haber espacio vuelve a marcar', async () => {
      vi.useFakeTimers();
      const compartido = new Llena();
      let reloj = 1_800_000_000_000;
      let alDescargar: () => void = () => undefined;
      const p = crearPestana(
        base({
          compartido,
          ahora: () => reloj,
          intervaloMs: 5000,
          alDescargar: (f) => (alDescargar = f),
        }),
      );
      await p.lista;
      const marca = () => compartido.getItem(`pestana.viva.${p.dueno()}`);
      compartido.lleno = true;
      reloj += 5000;
      expect(() => vi.advanceTimersByTime(15_000)).not.toThrow();
      expect(marca()).toBe('1800000000000');
      compartido.lleno = false;
      vi.advanceTimersByTime(5000);
      expect(marca()).toBe('1800000005000');
      alDescargar();
    });

    it('IT-109: si la primera marca no se puede escribir, `lista` se rechaza (no se sigue sin exclusión), y no queda sin atrapar si nadie la espera', async () => {
      const compartido = new Llena();
      compartido.lleno = true;
      const p = crearPestana(base({ compartido }));
      expect(p.dueno()).toMatch(/^id-/);
      await new Promise((r) => setTimeout(r));
      await expect(p.lista).rejects.toThrow('QuotaExceededError');
    });
  });

  it('solo guarda un identificador aleatorio de la pestaña: ni tokens ni datos del negocio', async () => {
    const sesion = new Memoria();
    const p = crearPestana(base({ sesion }));
    await p.lista;
    expect([...sesion.datos.entries()]).toEqual([['pestana.id', p.dueno()]]);
  });

  it('sin memoria de sesión no falla: cada recarga es un dueño nuevo', async () => {
    const p = crearPestana(base({ sesion: null, compartido: null }));
    await p.lista;
    expect(p.dueno()).toMatch(/^id-/);
  });
});
