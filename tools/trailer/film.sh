# film.sh SEED "scene@hour#weather ..." : shoots scenes for the trailer in the running game
cd "G:/DEV_ENV/projects/Mods/Vintage Story/vs-horizons-hulls"
if tasklist.exe | grep -qi "^Vintagestory.exe"; then echo PLAYING; exit 1; fi
export FILM_SEED="$1" FILM="$2" SIZE="${SIZE:-2552x1501}" FILM_FAR="${FILM_FAR:-384}"
date; python tests/client.py film > run/test/film-run.txt 2>&1; date; grep "film\|FILMED\|FAIL\|TIMEOUT\|rror" run/test/film-run.txt | cut -c1-300 | tail -40
