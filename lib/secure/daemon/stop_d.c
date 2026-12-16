/*    /secure/daemon/stop_d.c
 *    stoppath-20261209 (owner approval 2026-12-09, staged only): an orderly stop asked for from the server's own shell.
 *    ./mud.sh stop creates /secure/tmp/stop.request; within 2 seconds this daemon removes it and calls the shutdown()
 *    simul_efun, which saves every player (master save_all_users) and exits the driver with code 0. Before this, mud.sh
 *    stopped the driver with SIGTERM, which runs crash() inside a signal handler and aborts with a core dump.
 *    The request file is only tested for existence; its content is never read or run. /secure/tmp is writable in game
 *    only with secure privileges (secure/cfg/write.cfg).
 */

#define STOP_REQUEST "/secure/tmp/stop.request"
#define STOP_POLL 2

void check_request();

void create() {
    /* A request left over from before this boot must not stop the new boot. */
    if(file_size(STOP_REQUEST) >= 0) rm(STOP_REQUEST);
    call_out("check_request", STOP_POLL);
}

void check_request() {
    if(file_size(STOP_REQUEST) < 0) {
        call_out("check_request", STOP_POLL);
        return;
    }
    rm(STOP_REQUEST);
    log_file("adm/stop", ctime(time()) + ": stop requested from the shell (mud.sh stop); orderly shutdown.\n");
    shutdown(0);
    /* Still here: shutdown() refused. Keep watching so a later request can try again. */
    log_file("adm/stop", ctime(time()) + ": shutdown() did not stop the game.\n");
    call_out("check_request", STOP_POLL);
}
