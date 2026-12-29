"""Build the versioned transfer task data. Run from the repository root."""
import json
from pathlib import Path

# Each line contains the objective, input and expected result. @@ separates files.
# The final three families are reserved for evaluation after tuning.
FAMILIES = {
"reasoning": r"""
Find the heavier item. Return its name.|oak=4, pine=7|pine
Find the earliest time. Return the time.|red=14:20, blue=09:15|09:15
Determine whether the conclusion follows from the premises. Reply yes or no.|All fens are blue. All blue things float. All fens float.|yes
Find the only person who can be first. Return the name.|Ada before Ben; Ben before Cy|Ada
Find the next number using a constant ratio.|2, 6, 18, 54, ?|162
Determine whether the schedule has a conflict. Reply yes or no.|A 09:00-10:00; B 09:45-10:30|yes
Assign the only available room for Mira. Return the room.|Mira needs 8 seats. A has 6; B has 10 but is booked; C has 8 and is free.|C
Find the route with the lowest total cost. Return the route name.|A: 4+7+2; B: 3+4+5; C: 9+2+4|B
Find who owns the green box. Return the name.|Ada, Ben, Cy own red, green, blue. Ben owns blue. Ada does not own green. Each owns one.|Cy
Count valid assignments of A, B, C to slots 1, 2, 3. A before C, B not first, C not last.|All slots used once.|1
""",
"data": r"""
Return the sum of the values.|4, 7, 9|20
Return the number of rows with status open.|a,open\nb,closed\nc,open|2
Return the median of the values.|2, 9, 4, 7, 5|5
Return the ID with the highest score.|a,4\nb,11\nc,9|b
Return the total after a 10 percent discount, using exactly two decimal places.|100.00, 25.00|112.50
Return the number of unique customer IDs.|A,B,A,C,B,D|4
Return the sum of paid invoices only.|id,amount,status\n1,20,paid\n2,50,open\n3,35,paid|55
Return the department with the highest total spend.|sales,12\nops,18\nsales,15\nops,5|sales
Return missing invoice IDs, comma separated in order.|invoices: 1,2,3,4\npayments: 4,1|2,3
Return the net balance after ignoring duplicate transaction IDs and reversing refunds.|a,charge,80\nb,refund,15\na,charge,80\nc,charge,25\nb,refund,15|90
""",
"text": r"""
Return the first word.|quiet river flows|quiet
Return the number of lines.|one\ntwo\nthree|3
Return the words in alphabetical order, comma separated.|zebra apple maple|apple,maple,zebra
Return the initials of the full name.|Ada Mae Stone|AMS
Return the number of distinct words ignoring case.|Red blue red GREEN|3
Extract the email address from the text.|Contact Jo at jo@example.org today.|jo@example.org
Return the heading text without # marks, in order separated by commas.|# Start\nbody\n## Notes\ntext|Start,Notes
Return the line that contains the approval, ignoring case.|draft\nAPPROVED by Lee\nend|APPROVED by Lee
Return the title of the latest dated entry.|2025-01-03: Draft\n2025-03-02: Final\n2025-02-08: Review|Final
Return the IDs of entries marked active in the latest revision of each ID, sorted and comma separated.|A,1,active\nB,1,active\nA,3,inactive\nC,2,active\nB,2,active|B,C
""",
"coding": r"""
Write result.txt with the corrected Python expression for the off-by-one length.|def size(xs): return len(xs) - 1|def size(xs): return len(xs)
Write result.txt with the corrected comparison operator to include the boundary.|return age > 18|return age >= 18
Write result.txt with the corrected function, changing subtraction to addition.|def total(a, b): return a - b|def total(a, b): return a + b
Write result.txt with the function renamed from get_old to get_current.|def get_old(x): return x|def get_current(x): return x
Write result.txt with the corrected dictionary key from 'nme' to 'name'.|return row['nme']|return row['name']
Write result.txt with the default changed from None to an empty list literal.|items = None|items = []
Write result.txt with the exception changed from KeyError to ValueError.|raise KeyError('bad')|raise ValueError('bad')
Write result.txt with the corrected boolean expression using and instead of or.|return active or verified|return active and verified
Write result.txt replacing both incorrect identifiers old with current.|old = 2\nprint(old)|current = 2\nprint(current)
Write result.txt with the three fixes described in context.txt applied to input.txt. Preserve the line order.@@context.txt:Replace old with current, use + instead of -, and return total instead of 0.|def calc(old):\n    total = old - 1\n    return 0|def calc(current):\n    total = current + 1\n    return total
""",
"research": r"""
Return the author named in the source.|Title: Estuary\nAuthor: Lin|Lin
Return the publication year.|Published: 2024\nRevised: 2025|2024
Return the source ID supporting the claim that ice floats.|S1: Ice floats in water.\nS2: Salt dissolves.|S1
Return the current price from the newer source.@@new.txt:Price 12 on 2025-02-01|Old price 10 on 2024-01-01|12
Return which source is primary, S1 or S2.|S1: Interview with the inventor.\nS2: Blog summarizing the interview.|S1
Return unknown if the sources do not establish the launch date.|S1: Prototype in May.\nS2: Launch date not announced.|unknown
Return only the longest shared initial phrase of the two claims, excluding source IDs and trailing punctuation.|S1: The bridge opened in 2020.\nS2: The bridge opened in 2020 after repairs.|The bridge opened in 2020
Return the corrected count using the erratum.|Report: 81 samples.\nErratum: 18 samples, not 81.|18
Return the source IDs supporting both location and date, sorted and comma separated.|S1: Event in York on May 2.\nS2: Event in York.\nS3: Event on May 2.|S1,S3
Return the latest verified owner, using signed records over rumors.|2024 signed: owner Ana\n2025 rumor: owner Bo\n2025 signed: owner Cy|Cy
""",
"planning": r"""
Return the first step.|1. Gather 2. Review 3. Ship|Gather
Return the final deadline.|Draft Monday; review Wednesday; ship Friday|Friday
Return the order of steps, comma separated.|B needs A; C needs B|A,B,C
Return the earliest possible finish in hours with parallel work.|A takes 2h; B takes 3h; C takes 1h after A and B.|4
Return the task that can start immediately.|X needs Y; Y has no prerequisites; Z needs X|Y
Return the earliest free slot after 10:00.|Busy 09:00-10:30 and 11:00-12:00; slots 10:00,10:30,11:00,12:00|10:30
Return the final task on the critical path.|A 2h then C 4h; B 1h then C; project ends after C.|C
Return the first task to defer to meet a 5h budget while keeping the mandatory tasks.|A 2h mandatory; B 3h mandatory; C 1h optional|C
Return the order satisfying dependencies, comma separated.|D needs B and C; C needs A; B needs A; choose alphabetical order on ties.|A,B,C,D
Return the minimum finish time in hours. Each worker handles one task, two workers available.|A 2h; B 2h; C 2h needs A and B; D 1h needs C; E 1h needs A.|5
""",
"files": r"""
Write result.txt containing the first line of input.txt.|alpha\nbeta|alpha
Write result.txt containing the last line.|one\ntwo\nthree|three
Write result.txt with blank lines removed.|a\n\nb|a\nb
Write result.txt with entries sorted alphabetically, one per line.|pear\napple\nlime|apple\nlime\npear
Write result.txt with duplicate lines removed, keeping first occurrence order.|a\nb\na\nc|a\nb\nc
Write result.txt containing only lines beginning with ERROR.|INFO ok\nERROR disk\nWARN retry\nERROR net|ERROR disk\nERROR net
Write result.txt with lines from a.txt then b.txt.@@b.txt:second|first|first\nsecond
Write result.txt with the values from input.txt in reverse line order.|a\nb\nc\nd|d\nc\nb\na
Write result.txt containing lines common to a.txt and b.txt, sorted.@@b.txt:b\nc\nd|a\nb\nc|b\nc
Write result.txt with entries in manifest order, one line each. a.txt and b.txt contain the values.@@manifest.txt:b.txt,a.txt@@a.txt:apple@@b.txt:pear|Values are in the named files.|pear\napple
""",

}

def decode(value):
    return value.replace(r"\n", "\n")

tasks = []
for family, lines in FAMILIES.items():
    entries = [line for line in lines.strip().splitlines() if line]
    assert len(entries) == 10, family
    for index, line in enumerate(entries):
        prompt, source, expected = line.split("|")
        parts = prompt.split("@@")
        prompt = parts[0]
        files = {"input.txt": decode(source)}
        for part in parts[1:]:
            name, content = part.split(":", 1)
            files[name] = decode(content)
        output = "result.txt" if "Write result.txt" in prompt else None
        difficulty = "easy" if index < 2 else "intermediate" if index < 6 else "difficult" if index < 9 else "extreme"
        tasks.append(dict(id=f"transfer-{family}-{index+1:02}", area=family,
                          split="unseen" if family in ("recovery", "web", "automation") else "dev",
                          difficulty=difficulty, prompt=prompt,
                          files=files, expected=decode(expected), output=output))
from transfer_challenges import CHALLENGES
for task in tasks:
    family = task["area"]
    number = int(task["id"].rsplit("-", 1)[1])
    if number >= 7:
        challenge = CHALLENGES[family][number - 7]
        task.update(prompt=challenge["prompt"], files=challenge["files"], expected=challenge["expected"])
        task["output"] = "result.txt" if "Write result.txt" in challenge["prompt"] else None
        if "task_write" in challenge["prompt"]:
            task["extension"] = True

for task in tasks:
    sources = ", ".join(task["files"])
    prompt = f"Read all these files before answering or editing: {sources}. " + task["prompt"]
    if task.get("extension"):
        prompt += " Save a nonempty rule and read it back from instructions.md before creating result.txt."
    if task["output"]:
        prompt += " Write only the requested content to result.txt. Preserve other text and formatting."
    else:
        prompt += " Reply only with the requested value, without labels, units or formatting."
    if "," in task["expected"] and task["area"] != "coding":
        prompt += " Separate items with commas and no spaces."
    task["prompt"] = prompt

from transfer_simulations import tasks as simulated_tasks
tasks.extend(simulated_tasks())
assert len(tasks) == 100
Path("evaluation/AgentHarness.Evaluation/transfer.json").write_text(
    json.dumps(tasks, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
