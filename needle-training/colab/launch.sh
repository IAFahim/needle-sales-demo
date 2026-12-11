#!/usr/bin/env bash
cd /content/run
name=$1
mode=$2
last=$(grep "^$name " chain.log 2> /dev/null | tail -1)
case "$last" in
  *" start "*|*"end rc=0"*) echo "$name already: $last" ;;
  *) setsid nohup bash train.sh "$name" "$mode" > /dev/null 2>&1 < /dev/null & echo "$name launched" ;;
esac
