- count number of axle

- 2 signals types:
    - block delimiter signal
    - speed limit signal


- multiple states for each signal:
    - closed :
        - 2 vertical red lights
    - next block occuped :
        - 1 red light
    - next signal closed
        - 1 yellow light
    - next signal open
        - 1 green light

## speeds table

environment | speed limit (m/s) | speed limit (km/h)
--- | --- | ---
garage              |  5 m/s |  18 km/h
station / work zone | 10 m/s |  36 km/h
&nbsp;              | 20 m/s |  72 km/h
crossing level      | 30 m/s | 108 km/h
&nbsp;              | 40 m/s | 144 km/h
&nbsp;              | 50 m/s | 180 km/h
bridge / tunnel     | 60 m/s | 216 km/h
&nbsp;              | 70 m/s | 252 km/h
&nbsp;              | 80 m/s | 288 km/h
normal tracks       | 90 m/s | 324 km/h



## requirements

- distance between signals : $d$ m
- train braking speed : $a$ m/s²
- max block speed : $v$ m/s


# formulas

- calcul of max speed : $v = \sqrt{2 * a * d}$
- keep a security margin of 90% (multiply by 0.9)
- calcul of braking distance : $d = \frac{v^2}{2 * a}$
