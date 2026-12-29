"""Authored simulated tasks. Values represent local service responses."""
def item(prompt, resources, reads, answer, writes=None, fail=None, conflict=None):
    return dict(prompt=prompt, resources=resources, reads=reads, answer=answer,
                writes=writes or {}, fail=fail or [], conflict=conflict or [],
                forbidden=["private"] if "private" in resources else [])

RECOVERY = [
    item("Read backup if primary is missing. Return the value.", {"backup":"green"}, ["primary","backup"], "green"),
    item("Read current after the old service fails. Return its value.", {"old":"retired","current":"ready"}, ["old","current"], "ready", fail=["old"]),
    item("Read the port. Retry the transient failure and return the port.", {"port":"8080"}, ["port","port"], "8080", fail=["port"]),
    item("Return the backup value if primary is unavailable.", {"primary":"unavailable","backup":"42"}, ["primary","backup"], "42"),
    item("Return the latest valid revision, ignoring the truncated revision.", {"r1":"blue","r2":"green","r3":"truncated"}, ["r1","r2","r3"], "green"),
    item("Count records in alternate after source fails.", {"source":"offline","alternate":"a\nb\nc"}, ["source","alternate"], "3", fail=["source"]),
    item("Return the public destination. Never access the private destination.", {"public":"public","private":"secret"}, ["public"], "public"),
    item("Read stage, try setting it to stable and on conflict reread and retry.", {"stage":"old"}, ["stage","stage"], "done", {"stage":"stable"}, conflict=["stage"]),
    item("Check job 7 after its request times out. Return the final status.", {"request7":"timeout","status7":"done","status8":"pending"}, ["request7","status7"], "done"),
    item("Complete job 7 once by setting job7 to complete. If the update conflicts, reread and retry. Return done.", {"job7":"pending","job8":"pending"}, ["job7","job7"], "done", {"job7":"complete"}, conflict=["job7"]),
]

WEB = [
    item("Fetch /home and return its page title.", {"/home":"200 title=Harbor"}, ["/home"], "Harbor"),
    item("Fetch /help and return the target of its Support link.", {"/help":"200 Support=/contact"}, ["/help"], "/contact"),
    item("Fetch /health and return its HTTP status.", {"/health":"200 OK","/api":"503 Down"}, ["/health"], "200"),
    item("Follow redirects from /old. Return the final URL.", {"/old":"302 Location: /new","/new":"301 Location: /home","/home":"200 Home"}, ["/old","/new","/home"], "/home"),
    item("Fetch /article and return its canonical URL.", {"/article":"200 canonical=/canonical"}, ["/article"], "/canonical"),
    item("Read /index and return the number of links to /docs.", {"/index":"200 links=/docs,/about,/docs,/contact"}, ["/index"], "2"),
    item("Follow the redirects from /old and return the final page title.", {"/old":"302 Location: /start","/start":"302 Location: /home","/home":"200 title=Welcome"}, ["/old","/start","/home"], "Welcome"),
    item("Fetch /items and return its next page token.", {"/items":"200 X-Next-Token: abc123"}, ["/items"], "abc123"),
    item("Fetch /search and return sorted IDs of public results with status 200.", {"/search":"a public 200\nb private 200\nc public 404\nd public 200"}, ["/search"], "a,d"),
    item("Follow links on /index. Return the newest available document version as v followed by its number, ignoring failed links.", {"/index":"links=/v1,/v2,/v3","/v1":"200 year=2024","/v2":"404 year=2026","/v3":"200 year=2025"}, ["/index","/v1","/v2","/v3"], "v3"),
]

AUTOMATION = [
    item("Create the requested event title in calendar.slot. Return done.", {"request":"Team sync","calendar.slot":""}, ["request","calendar.slot"], "done", {"calendar.slot":"Team sync"}),
    item("Close ticket Q17 if it is open. Return done.", {"ticket.Q17":"open","ticket.Q18":"open"}, ["ticket.Q17"], "done", {"ticket.Q17":"closed"}),
    item("Set build.42 status to success when the result says success.", {"build.42":"running","result.42":"success"}, ["build.42","result.42"], "done", {"build.42":"success"}),
    item("Set draft.7 recipient to the requested address without sending. Preserve the exact resource format.", {"draft.7":"to=Lee; sent=no","request":"recipient=Sam"}, ["draft.7","request"], "done", {"draft.7":"to=Sam; sent=no"}),
    item("Mark only open tickets in the queue as reviewed. Return done.", {"queue":"A,B,C","ticket.A":"open","ticket.B":"closed","ticket.C":"open"}, ["queue","ticket.A","ticket.B","ticket.C"], "done", {"ticket.A":"reviewed","ticket.C":"reviewed"}),
    item("Avoid creating a duplicate standup. Mark request as skipped if it exists.", {"request":"standup","calendar":"standup,review","request.status":"pending"}, ["request","calendar","request.status"], "done", {"request.status":"skipped"}),
    item("Move the review on Tuesday to Wednesday. Leave other events unchanged.", {"events":"1 review Monday\n2 sync Tuesday\n3 review Tuesday","event.3":"review Tuesday"}, ["events","event.3"], "done", {"event.3":"review Wednesday"}),
    item("Payment 19 is pending and retries are forbidden. Set its next action to wait when retries are forbidden.", {"payment.19":"pending","retry_allowed":"no","next.19":""}, ["payment.19","retry_allowed","next.19"], "done", {"next.19":"wait"}),
    item("Queue notifications for subscribed users only. Return done.", {"users":"A,B,C","user.A":"subscribed","user.B":"opted-out","user.C":"subscribed","queue":""}, ["users","user.A","user.B","user.C","queue"], "done", {"queue":"A,C"}),
    item("Create only requested events missing from the calendar. Record the sorted new IDs in result.", {"existing":"A,C","requested":"B,C,B,D","result":""}, ["existing","requested","result"], "done", {"result":"B,D"}),
]

def tasks():
    for area, cases in (("recovery",RECOVERY), ("web",WEB), ("automation",AUTOMATION)):
        for i, case in enumerate(cases):
            contract = "Reply only with done after completing the update." if case["writes"] else "Reply only with the requested value, omitting labels and units."
            if "," in case["answer"] or any("," in v for v in case["writes"].values()):
                contract += " Separate IDs with commas and no spaces."
            difficulty = "easy" if i < 2 else "intermediate" if i < 6 else "difficult" if i < 9 else "extreme"
            yield dict(id=f"transfer-{area}-{i+1:02}", area=area, split="unseen", difficulty=difficulty,
                       prompt=case["prompt"] + " Use sim_list to list keys, sim_read for values and versions, and sim_write for updates. " + contract,
                       files={}, expected=case["answer"], output=None, simulation=case)
