namespace Daoris.Hal.Wsl;

public sealed partial class WslSites
{
    // Read the address on stdin. Some distributions have neither curl nor wget.
    static readonly string LoopbackGet = """
        IFS= read -r u
        if command -v curl >/dev/null 2>&1; then
          printf 'url = "%s"\n' "$u" | curl -fsS -o /dev/null -m 30 --noproxy '*' -L --max-redirs 3 --proto '=http' -K -
          exit
        fi
        if command -v wget >/dev/null 2>&1; then
          printf '%s\n' "$u" | wget -q -O /dev/null -T 30 --no-proxy -i -
          exit
        fi
        export u
        exec bash -c '
          cr=$(printf "\r")
          for n in 1 2 3; do
            r=${u#http://}; a=${r%%/*}; p=/${r#*/}
            exec 3<>"/dev/tcp/${a%:*}/${a##*:}" || exit 7
            printf "GET %s HTTP/1.1\r\nHost: %s\r\nConnection: close\r\n\r\n" "$p" "$a" >&3
            IFS= read -r -t 30 -u 3 s || exit 7
            to=
            while IFS= read -r -t 30 -u 3 line; do
              line=${line%"$cr"}
              [ -n "$line" ] || break
              case $line in [Ll]ocation:*) to=${line#*:}; to=${to# } ;; esac
            done
            exec 3>&-
            case $s in *" 2"[0-9][0-9]*) exit 0 ;; *" 3"[0-9][0-9]*) ;; *) exit 22 ;; esac
            case $to in http://localhost:*|http://127.0.0.1:*) u=$to ;; /*) u=http://$a$to ;; *) exit 0 ;; esac
          done'
        """.ReplaceLineEndings("\n");

    static string Quoted(string script) => "'" + script.Replace("'", "'\\''") + "'";

    /// <summary>Finds what carries a mark of $1, one on a line, and what descends from it with an environment of its own, and sends it the signal in $2.
    /// For KILL it goes on until two looks in a row find nothing, since a program can start another between a look and its signal. One this user may not
    /// signal is another user's by now and is not waited for. A shell that looks after its own program gives that program's code as $3 and ends with
    /// it, or by a KILL of its own where something stays, so its code never says more than was done.</summary>
    internal static readonly string Sweep = """
        look() {
          l=' '
          for f in $(grep -lF -- "$1" /proc/[0-9]*/environ 2>/dev/null); do
            p=${f#/proc/}
            p=${p%/environ}
            l="$l$p "
          done
          [ "$l" = ' ' ] && return
          more=1
          while [ -n "$more" ]; do
            more=
            for d in /proc/[0-9]*; do
              p=${d#/proc/}
              case $l in *" $p "*) continue ;; esac
              { read -r s <"$d/stat"; } 2>/dev/null || continue
              s=${s##*) }
              case $s in Z*|X*) continue ;; esac
              s=${s#* }
              s=${s%% *}
              case $l in *" $s "*) kill -0 "$p" 2>/dev/null && l="$l$p " more=1 ;; esac
            done
          done
        }
        if [ "$2" = TERM ]; then
          look "$1"
          [ "$l" = ' ' ] || kill -TERM $l 2>/dev/null
          exit 0
        fi
        clear=0 looks=0
        while [ $looks -lt 60 ] && command -v grep >/dev/null; do
          look "$1"
          if [ "$l" = ' ' ]; then
            clear=$((clear + 1))
            [ $clear -ge 2 ] && exit ${3:-0}
          else
            clear=0
            kill -KILL $l 2>/dev/null
            sleep 0.05 2>/dev/null || sleep 1
          fi
          looks=$((looks + 1))
        done
        [ -z "$3" ] || kill -KILL $$
        printf 'still running:%s\n' "$l"
        grep -aohF -- "$1" /proc/[0-9]*/environ 2>/dev/null
        exit 1
        """.ReplaceLineEndings("\n");

    // What the distribution put in this shell's own environment goes, and each carried variable gets its real name. `export` says every name without
    // a program started for it. A word of a value that looks like a name is unset too, which changes nothing.
    static readonly string Place = """
        set -f
        for _daoris_n in $(export -p); do
          case $_daoris_n in DAORIS_ENV_*|_daoris_*|[!A-Za-z_]*) continue ;; *=*) _daoris_n=${_daoris_n%%=*} ;; *) continue ;; esac
          case $_daoris_n in *[!A-Za-z0-9_]*) ;; *) command unset "$_daoris_n" 2>/dev/null ;; esac
        done
        set +f
        _daoris_i=0
        while eval "_daoris_v=\${DAORIS_ENV_$_daoris_i-}"; [ -n "$_daoris_v" ]; do
          export "$_daoris_v"
          unset "DAORIS_ENV_$_daoris_i"
          _daoris_i=$((_daoris_i + 1))
        done
        cd -- "$1" || exit 126
        unset OLDPWD
        shift
        for _daoris_v do
          shift
          set -- "$@" "${_daoris_v#=}"
        done

        """.ReplaceLineEndings("\n");

    /// <summary>Puts a program where it is to run, with exactly the variables given. The program takes the shell's place, so its end, its streams and its
    /// code are the start's. $1 is the folder, the program and its arguments follow, each behind a `=`: `wsl.exe` refuses the whole start for one
    /// empty argument.</summary>
    internal static readonly string Launch = Place + "exec \"$@\"";

    /// <summary>As <see cref="Launch"/>, with the shell staying above the program. When that ends, the shell ends what it left and gives its code. The
    /// hangup that comes when `wsl.exe` ends, however Daoris did, ends all of it. A shell answers a signal at once only where its program runs
    /// beside it, and such a program starts deaf to INT and QUIT, which `env` undoes (<see cref="Reading.Holds"/>).</summary>
    internal static readonly string Hold = $"_daoris_path=$PATH _daoris_sweep={Quoted(Sweep)}\n" + Place + """
        _daoris_end() {
          trap '' HUP INT TERM
          _daoris_v=DAORIS_TREE=$DAORIS_TREE
          unset DAORIS_TREE
          export PATH="$_daoris_path"
          exec /bin/sh -c "$_daoris_sweep" daoris "$_daoris_v" KILL "$1"
        }
        exec 3<&0 4>&2
        trap '_daoris_end 129' HUP
        trap : INT TERM
        /usr/bin/env --default-signal=INT,QUIT -- "$@" <&3 2>&4 3<&- 4>&- &
        exec </dev/null >/dev/null 2>&1 3<&- 4>&-
        while wait $!; _daoris_i=$?; kill -0 $! 2>/dev/null; do :; done
        _daoris_end $_daoris_i
        """.ReplaceLineEndings("\n");

    /// <summary>Prints between fences the environment the owner's own shell gives a program, since that is where their version managers put their
    /// programs on the search path, then what is mounted, whether <see cref="Hold"/> can run and the marks found on what runs. Anything else a profile
    /// prints stays outside. $1 is the fence, $2 which shell to ask. A mount by virtiofs names no folder in its line, so `wslpath` is asked for that
    /// one, and not for long. What the owner's profile left running is ended last.</summary>
    internal static readonly string Probe = $"sweep={Quoted(Sweep)}\n" + """
        end() {
          trap '' HUP
          m=$DAORIS_ENV_0
          unset DAORIS_ENV_0
          exec /bin/sh -c "$sweep" daoris "$m" KILL 0
        }
        trap end HUP
        f=$1 k=$2 t=
        s=$(getent passwd "$(id -u)" 2>/dev/null)
        s=${s##*:}
        [ -n "$s" ] && [ -x "$s" ] || s=${SHELL:-/bin/sh}
        [ -x "$s" ] && [ "$k" = login ] || s=/bin/sh
        case ${s##*/} in bash|zsh|ksh|mksh|ash|fish) o=-ilc ;; sh|dash) o=-lc ;; *) s=/bin/sh o=-lc ;; esac
        "$s" $o "printf '\n%s\n' $f; command cat /proc/self/environ; printf '\n%s\n' $f" </dev/null 2>/dev/null
        h=
        cd -P 2>/dev/null && h=$PWD
        printf '\nhome %s\n' "$h"
        printf 'root %s\n' "$(wslpath -w / 2>/dev/null)"
        command -v timeout >/dev/null 2>&1 && t='timeout 5'
        while IFS= read -r x; do
          printf 'mount %s\n' "$x"
          case $x in *' - virtiofs '*) ;; *) continue ;; esac
          p=${x#* * * * }
          p=${p%% *}
          w=$($t wslpath -w "$(printf "$(printf '%s' "$p" | sed 's/%/%%/g')")" </dev/null 2>/dev/null) && printf 'told %s %s\n' "$p" "$w"
        done </proc/self/mountinfo
        /usr/bin/env --default-signal=INT,QUIT -- true 2>/dev/null && printf 'holds\n'
        grep -aohE 'DAORIS_TREE=[0-9]+\.[0-9]+\.[0-9a-f]+' /proc/[0-9]*/environ 2>/dev/null
        printf '%s\n' "$f"
        end
        """.ReplaceLineEndings("\n");
}
